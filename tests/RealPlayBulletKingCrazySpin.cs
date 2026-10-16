// #32: observe the configured NORMAL BulletKingCrazySpin1, never synthesize its 238 shots.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string CrazySpinInstanceId = "bulletking-crazy-spin-pattern";
    private bool CrazySpinMode { get { return projectileInstanceId == CrazySpinInstanceId; } }
    private sealed class CrazySpinRoot
    {
        public Bullet root;
        public Transform transform;
        public int group, endTick = -1;
        public bool forced;
        public readonly List<CrazySpinShot> children = new List<CrazySpinShot>();
    }
    private sealed class CrazySpinShot
    {
        public Bullet bullet;
        public Projectile projectile;
        public CrazySpinRoot root;
        public int ordinal, emissionTick;
        public uint worldId;
        public float direction, speed, damage;
        public Vector2 offset;
        public long emittedAt, endedAt;
        public bool visible, hitsPlayer, hitsTiles;
        public string termination;
    }
    // Evidence DTOs use named [Serializable] types, never anonymous objects: fsSerializer only
    // emits public fields of a known type, so an anonymous object serializes to just "$type" and
    // the outer native test can never read the observations.
    [Serializable]
    private sealed class CrazySpinResourceEvidence
    {
        public string bankKey, configuredPrefab, nativeClone, sprite, material;
        public List<string> components;
        public float initialDamage;
        public bool initialHitsPlayer, initialHitsTiles, nativeEffectsUnmodified;
    }
    [Serializable]
    private sealed class CrazySpinShotEvidence
    {
        public int ordinal, emissionTick;
        public long emittedAt, endedAt;
        public float direction, speed, offsetX, offsetY, damage;
        public uint worldId;
        public string termination;
        public bool visible, collidesWithPlayer, collidesWithTileMap;
    }
    [Serializable]
    private sealed class CrazySpinRootEvidence
    {
        public int group, endLogicalTick;
        public string type;
        public bool forced;
        public List<CrazySpinShotEvidence> children;
    }
    [Serializable]
    private sealed class CrazySpinEvidence
    {
        public int schema, issue, groups, requestedCount, emitted, peakCount, sourcePeak,
            peakSourceAwaitingWorldId, unbound, duplicates, rows, rowDrops, frameDrops, frames,
            framesOver50, framesOver100, gc0, arenaRoomIndex, arenaPrototypeIndex;
        public string instanceId, projectileId, role, status, selector, selectorPath, bankKey,
            measurement, arenaIdentity, arenaLayoutHash, boundary;
        public bool hard, arenaRequested, arenaIdentityOk, arenaEntrance,
            collisionAndDamageUnmodified, nativeEffectsUnmodified;
        public float sampleSeconds, p50Ms, p95Ms, p99Ms, maximumMs, fixtureHealth;
        public CrazySpinResourceEvidence resource;
        public List<CrazySpinRootEvidence> roots;
        public List<uint> worldIds;
        public List<ProjectileInstanceCheck> checks;
    }
    private readonly Dictionary<Bullet, CrazySpinRoot> crazySpinRoots = new Dictionary<Bullet, CrazySpinRoot>();
    private readonly Dictionary<Transform, CrazySpinRoot> crazySpinTransforms = new Dictionary<Transform, CrazySpinRoot>();
    private readonly Dictionary<Bullet, CrazySpinShot> crazySpinShots = new Dictionary<Bullet, CrazySpinShot>();
    private readonly List<GameObject> crazySpinSources = new List<GameObject>();
    private readonly HashSet<uint> crazySpinSeen = new HashSet<uint>();
    private readonly List<string> crazySpinMotionRows = new List<string>();
    private readonly List<string> crazySpinCounts = new List<string>();
    private readonly List<ProjectileInstanceCheck> crazySpinChecks = new List<ProjectileInstanceCheck>();
    private AIActor crazySpinActor;
    private AIBulletBank crazySpinBank;
    private bool crazySpinRunning, crazySpinMotion;
    private int crazySpinGroups, crazySpinUnbound, crazySpinDuplicates, crazySpinPeak, crazySpinSourcePeak,
        crazySpinPendingPeak, crazySpinRowDrops;
    private string crazySpinStatus = "NOT_OBSERVED", crazySpinSelectorPath;
    private float crazySpinStarted;
    private CrazySpinResourceEvidence crazySpinResource;

    private void InstallCrazySpinDiagnostics(Harmony observation)
    {
        if (!CrazySpinMode) return;
        crazySpinMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "CrazySpinAfterRootTick"));
        observation.Patch(AccessTools.Method(typeof(Bullet), "ForceEnd"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "CrazySpinBeforeRootForceEnd"));
    }

    public static void CrazySpinAfterRootTick(Bullet __instance)
    {
        RealPlayProbe probe = instance;
        CrazySpinRoot root;
        if (probe == null || !probe.CrazySpinMode || !probe.crazySpinRoots.TryGetValue(__instance, out root)
            || root.endTick >= 0 || !__instance.IsEnded) return;
        root.endTick = __instance.Tick - 1;
    }

    public static void CrazySpinBeforeRootForceEnd(Bullet __instance)
    {
        RealPlayProbe probe = instance;
        CrazySpinRoot root;
        if (probe == null || !probe.CrazySpinMode || !probe.crazySpinRoots.TryGetValue(__instance, out root)
            || root.endTick >= 0) return;
        root.endTick = __instance.Tick;
        root.forced = true;
    }

    private void OnCrazySpinSpawned(Bullet bullet, Projectile projectile)
    {
        if (!crazySpinRunning || bullet == null || projectile == null) return;
        if (crazySpinShots.ContainsKey(bullet)) { crazySpinDuplicates++; return; }
        CrazySpinRoot root;
        if (bullet.RootTransform == null || !crazySpinTransforms.TryGetValue(bullet.RootTransform, out root))
        { crazySpinUnbound++; return; }
        CrazySpinShot shot = new CrazySpinShot { bullet = bullet, projectile = projectile, root = root,
            ordinal = root.children.Count, emissionTick = root.root.Tick, direction = bullet.Direction,
            speed = bullet.Speed, damage = projectile.baseData.damage, offset = bullet.Position - root.root.Position,
            emittedAt = Stopwatch.GetTimestamp(), visible = projectile.sprite != null
                && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled
                && projectile.gameObject.activeInHierarchy,
            hitsPlayer = projectile.collidesWithPlayer,
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap };
        root.children.Add(shot);
        crazySpinShots.Add(bullet, shot);
        projectile.OnDestruction += delegate(Projectile ending) {
            if (shot.endedAt == 0) shot.endedAt = Stopwatch.GetTimestamp();
        };
        if (crazySpinResource == null)
        {
            List<string> components = new List<string>();
            foreach (Component component in projectile.GetComponents<Component>())
                if (component != null) components.Add(component.GetType().FullName);
            AIBulletBank.Entry entry = crazySpinBank.GetBullet("default_novfx");
            crazySpinResource = new CrazySpinResourceEvidence { bankKey = bullet.BankName,
                configuredPrefab = entry == null || entry.BulletObject == null ? null : entry.BulletObject.name,
                nativeClone = projectile.name, components = components,
                sprite = projectile.sprite == null ? null : projectile.sprite.name,
                material = projectile.sprite == null || projectile.sprite.renderer == null
                    || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name,
                initialDamage = shot.damage, initialHitsPlayer = shot.hitsPlayer, initialHitsTiles = shot.hitsTiles,
                nativeEffectsUnmodified = true };
        }
    }

    private void CrazySpinRefreshId(CrazySpinShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        if (ids != null) ids.TryGetValue(shot.projectile, out shot.worldId);
    }

    private void RecordCrazySpinTermination(Bullet bullet, string kind, string detail)
    {
        CrazySpinShot shot;
        if (!crazySpinRunning || bullet == null || !crazySpinShots.TryGetValue(bullet, out shot)) return;
        CrazySpinRefreshId(shot);
        // Script completion is not projectile completion. Only actual native object inactivity below
        // ends the shot; this callback records its native cause without shortening its lifetime.
        if (shot.termination == null) shot.termination = kind + ":" + detail;
    }

    private void ObserveCrazySpinFrame()
    {
        if (!crazySpinRunning) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>(
            role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (ids == null) return;
        crazySpinPeak = Math.Max(crazySpinPeak, ids.Count);
        int sourceLive = 0, pending = 0;
        foreach (CrazySpinShot shot in crazySpinShots.Values)
        {
            CrazySpinRefreshId(shot);
            bool active = shot.endedAt == 0 && shot.projectile != null && shot.projectile.gameObject.activeInHierarchy;
            if (active) { sourceLive++; if (shot.worldId == 0) pending++; }
            else if (shot.endedAt == 0) shot.endedAt = Stopwatch.GetTimestamp();
        }
        crazySpinSourcePeak = Math.Max(crazySpinSourcePeak, sourceLive);
        crazySpinPendingPeak = Math.Max(crazySpinPendingPeak, pending);
        long now = Stopwatch.GetTimestamp();
        if (crazySpinCounts.Count < 20000)
            crazySpinCounts.Add(now + "\t" + Time.frameCount + "\t" + crazySpinShots.Count + "\t"
                + sourceLive + "\t" + ids.Count + "\t" + pending + "\t" + GC.CollectionCount(0));
        else crazySpinRowDrops++;
        foreach (KeyValuePair<Projectile, uint> pair in ids)
        {
            if (pair.Value != 0) crazySpinSeen.Add(pair.Value);
            if (!crazySpinMotion || pair.Key == null || pair.Key.specRigidbody == null) continue;
            if (crazySpinMotionRows.Count >= 200000) { crazySpinRowDrops++; continue; }
            Vector2 point = pair.Key.specRigidbody.UnitCenter;
            crazySpinMotionRows.Add(now + "\t" + Time.frameCount + "\t" + pair.Value + "\t"
                + F(point.x) + "\t" + F(point.y));
        }
    }

    private void CrazySpinCheck(bool passed, string name)
    {
        crazySpinChecks.Add(new ProjectileInstanceCheck { name = name, passed = passed,
            status = passed ? null : "FAIL_NATIVE" });
        Log("CRAZYSPIN-CHECK " + passed + " " + name);
    }

    private void ValidateCrazySpin()
    {
        CrazySpinCheck(crazySpinPeak > 0 && crazySpinSeen.Count == crazySpinGroups * 238,
            "native world observed every requested original projectile ID");
        CrazySpinCheck(projectileCaseMap != null && projectileCaseMap.Count == 0, "native world drained without hidden backlog");
        CrazySpinCheck(crazySpinRowDrops == 0 && projectileCaseFrameDrops == 0, "bounded motion/count/frame evidence is complete");
        if (role != "A")
        { CrazySpinCheck(crazySpinRoots.Count == 0 && crazySpinShots.Count == 0, "client does not replay the original root"); return; }
        CrazySpinCheck(crazySpinRoots.Count == crazySpinGroups && crazySpinShots.Count == crazySpinGroups * 238
            && crazySpinUnbound == 0 && crazySpinDuplicates == 0, "original root bindings and exact requested 238-shot counts");
        foreach (CrazySpinRoot root in crazySpinRoots.Values)
        {
            bool sequence = root.children.Count == 238, nativeBodies = sequence, ended = sequence;
            for (int i = 0; i < root.children.Count; i++)
            {
                CrazySpinShot shot = root.children[i];
                bool final = i >= 174;
                float angle = final ? (i - 174) * 360f / 64f : (i % 6) * 60f + (i / 6) * 37f;
                int tick = final ? 174 : (i / 6) * 6;
                Vector2 offset = final ? Vector2.zero : BraveMathCollege.DegreesToVector(angle, 1.66f);
                if (shot.ordinal != i || shot.emissionTick != tick || shot.bullet.BankName != "default_novfx"
                    || Mathf.Abs(Mathf.DeltaAngle(angle, shot.direction)) > .01f
                    || Mathf.Abs(shot.speed - (final ? 8f : 7f)) > .001f
                    || Vector2.Distance(shot.offset, offset) > .02f) sequence = false;
                if (!shot.visible || !shot.hitsPlayer || shot.damage <= 0f || shot.worldId == 0) nativeBodies = false;
                if (shot.endedAt == 0) ended = false;
            }
            CrazySpinCheck(root.root.GetType() == typeof(BulletKingCrazySpin1), "normal configured root, not Hard group " + root.group);
            CrazySpinCheck(sequence, "29x6 at six ticks/37 degrees then64 at speed8, offsets and exact order group " + root.group);
            CrazySpinCheck(nativeBodies, "original default_novfx visible native damage/world identities group " + root.group);
            CrazySpinCheck(root.endTick == 174 && !root.forced && ended,
                "root and actual projectile lifetimes complete before cleanup group " + root.group);
        }
    }

    private void InitializeCrazySpinSource(BulletScriptSource source, int group)
    {
        source.RootBullet = source.BulletScript.CreateInstance();
        Bullet nativeRoot = source.RootBullet;
        nativeRoot.BulletManager = source.BulletManager;
        nativeRoot.RootTransform = source.transform;
        nativeRoot.Position = source.transform.position.XY();
        nativeRoot.Direction = source.transform.rotation.eulerAngles.z;
        CrazySpinRoot root = new CrazySpinRoot { root = nativeRoot, transform = source.transform, group = group };
        crazySpinRoots.Add(nativeRoot, root); crazySpinTransforms.Add(root.transform, root);
        // BulletScriptSource.Initialize immediately updates the root, so bind before it can fire.
        nativeRoot.Initialize();
        source.Update();
    }

    private IEnumerator CrazySpinChecks()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool forced = player.usingForcedInput, adjusted = false;
        Vector2 input = player.forcedInput;
        int frameRate = Application.targetFrameRate, vsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = 32;
            int count = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            if (count < 238 || count % 238 != 0) throw new InvalidOperationException("CrazySpin needs whole 238-shot patterns.");
            crazySpinGroups = count / 238;
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk) throw new InvalidOperationException("CrazySpin fixture arena is not established.");
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            ProjectileInstanceArena.CountGeneratedCells(room, out instanceArenaOpenCells, out instanceArenaTotalCells);
            if (player.healthHaver.PreventAllDamage) throw new InvalidOperationException("Normal damage must remain enabled.");
            player.healthHaver.SetHealthMaximum(1000f); player.healthHaver.ForceSetCurrentHealth(1000f); adjusted = true;
            Vector2 center = room.area.UnitCenter;
            player.WarpToPoint(center + new Vector2(role == "A" ? 9f : -9f, -8f), false, true);
            BulletScriptSelector selector = null;
            if (role == "A")
            {
                AIActor prefab = EnemyDatabase.GetOrLoadByGuid(BulletKingGuid);
                crazySpinActor = AIActor.Spawn(prefab, center, room, false, AIActor.AwakenAnimationType.Default, false);
                if (crazySpinActor == null || crazySpinActor.bulletBank == null)
                    throw new InvalidOperationException("Original BulletKing actor/bank did not spawn.");
                if (crazySpinActor.behaviorSpeculator != null) crazySpinActor.behaviorSpeculator.enabled = false;
                if (crazySpinActor.aiShooter != null) crazySpinActor.aiShooter.enabled = false;
                crazySpinActor.State = AIActor.ActorState.Normal; crazySpinActor.IsGone = false;
                crazySpinBank = crazySpinActor.bulletBank;
                crazySpinBank.OnBulletSpawned += OnCrazySpinSpawned;
                yield return Wait("CrazySpin native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == crazySpinActor) return true;
                    return false;
                }, 10f);
                if (!FindBulletKingSelector(crazySpinActor, typeof(BulletKingCrazySpin1), out selector, out crazySpinSelectorPath))
                    throw new InvalidOperationException("Configured NORMAL CrazySpin1 was not found: " + crazySpinSelectorPath);
            }
            yield return Barrier("crazyspin-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000); projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("crazyspin-idle");
            BeginProjectileCasePhase(2); instancePhase = 2; crazySpinRunning = true;
            crazySpinStarted = Time.realtimeSinceStartup;
            yield return Barrier("crazyspin-observers-ready");
            Log("CRAZYSPIN begin original-normal groups=" + crazySpinGroups + " requested=" + count
                + " measurement=" + (crazySpinMotion ? "Motion" : "Performance") + " health=1000 normal-damage=true");
            if (role == "A") for (int group = 0; group < crazySpinGroups; group++)
            {
                GameObject obj = new GameObject("etgm-crazyspin-source-" + group); crazySpinSources.Add(obj);
                obj.transform.position = center;
                BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
                source.BulletManager = crazySpinBank; source.BulletScript = selector;
                InitializeCrazySpinSource(source, group);
            }
            while (Time.realtimeSinceStartup - crazySpinStarted < seconds)
            {
                bool ended = crazySpinSeen.Count == count && projectileCaseMap != null && projectileCaseMap.Count == 0;
                if (role == "A")
                {
                    ended = crazySpinShots.Count == count;
                    foreach (CrazySpinRoot root in crazySpinRoots.Values) if (root.endTick < 0) ended = false;
                    foreach (CrazySpinShot shot in crazySpinShots.Values) if (shot.endedAt == 0) ended = false;
                }
                if (ended) break;
                yield return null;
            }
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f); ObserveCrazySpinFrame();
            ValidateCrazySpin(); crazySpinStatus = "OBSERVED_REVIEW_REQUIRED";
            foreach (ProjectileInstanceCheck check in crazySpinChecks) if (!check.passed) crazySpinStatus = "FAIL_NATIVE";
            WriteCrazySpinEvidence(); yield return Barrier("crazyspin-evidence");
            Check(crazySpinStatus == "OBSERVED_REVIEW_REQUIRED", "original CrazySpin native observations recorded");
            yield return Barrier("crazyspin-complete");
        }
        finally
        {
            crazySpinRunning = false; instancePhase = 0; BeginProjectileCasePhase(0);
            Application.targetFrameRate = frameRate; QualitySettings.vSyncCount = vsync;
            if (player != null) { player.usingForcedInput = forced; player.forcedInput = input; }
            if (crazySpinBank != null) crazySpinBank.OnBulletSpawned -= OnCrazySpinSpawned;
            // Only cleanup after validation/evidence; the earlier actual lifetime checks cannot be
            // made green by this owned teardown.
            foreach (CrazySpinShot shot in crazySpinShots.Values) if (shot.projectile != null) shot.projectile.DieInAir();
            foreach (GameObject obj in crazySpinSources) if (obj != null) UnityEngine.Object.Destroy(obj);
            if (crazySpinActor != null) UnityEngine.Object.Destroy(crazySpinActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            { player.healthHaver.SetHealthMaximum(maximum); player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth())); }
            WriteCrazySpinEvidence();
        }
    }

    private void WriteCrazySpinEvidence()
    {
        List<CrazySpinRootEvidence> roots = new List<CrazySpinRootEvidence>();
        foreach (CrazySpinRoot root in crazySpinRoots.Values)
        {
            List<CrazySpinShotEvidence> children = new List<CrazySpinShotEvidence>();
            foreach (CrazySpinShot shot in root.children)
                children.Add(new CrazySpinShotEvidence { ordinal = shot.ordinal, emissionTick = shot.emissionTick, emittedAt = shot.emittedAt,
                    direction = shot.direction, speed = shot.speed, offsetX = shot.offset.x, offsetY = shot.offset.y,
                    worldId = shot.worldId, endedAt = shot.endedAt, termination = shot.termination,
                    visible = shot.visible, damage = shot.damage, collidesWithPlayer = shot.hitsPlayer, collidesWithTileMap = shot.hitsTiles });
            roots.Add(new CrazySpinRootEvidence { group = root.group, type = root.root.GetType().FullName,
                endLogicalTick = root.endTick, forced = root.forced, children = children });
        }
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, gcFirst = -1, gcLast = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "crazyspin-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                writer.WriteLine(F(frame.seconds) + "\t" + frame.phase + "\t" + F(frame.ms) + "\t" + frame.count
                    + "\t" + frame.gc0 + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms); if (frame.ms > 50f) over50++; if (frame.ms > 100f) over100++;
                if (gcFirst < 0) gcFirst = frame.gc0; gcLast = frame.gc0;
            }
        }
        times.Sort();
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "crazyspin-counts.tsv")))
        {
            writer.WriteLine("stopwatchTick\tframe\temitted\tsourceLive\tworldLive\tsourceAwaitingWorldId\tgc0");
            foreach (string row in crazySpinCounts) writer.WriteLine(row);
        }
        if (crazySpinMotion)
        {
            using (StreamWriter writer = new StreamWriter(Path.Combine(output, "crazyspin-motion.tsv")))
            {
                writer.WriteLine("stopwatchTick\tframe\tworldId\tx\ty");
                foreach (string row in crazySpinMotionRows) writer.WriteLine(row);
            }
        }
        CrazySpinEvidence evidence = new CrazySpinEvidence { schema = 1, issue = 32, instanceId = CrazySpinInstanceId,
            projectileId = "PATTERN-BOSS-BULLETKING-CRAZY-SPIN", role = role, status = crazySpinStatus,
            selector = "BulletKingCrazySpin1", selectorPath = crazySpinSelectorPath, hard = false,
            bankKey = "default_novfx", resource = crazySpinResource, groups = crazySpinGroups,
            requestedCount = crazySpinGroups * 238, emitted = crazySpinShots.Count, roots = roots,
            worldIds = new List<uint>(crazySpinSeen), peakCount = crazySpinPeak, sourcePeak = crazySpinSourcePeak,
            peakSourceAwaitingWorldId = crazySpinPendingPeak, unbound = crazySpinUnbound, duplicates = crazySpinDuplicates,
            measurement = crazySpinMotion ? "Motion" : "Performance", rows = crazySpinMotionRows.Count,
            rowDrops = crazySpinRowDrops, frameDrops = projectileCaseFrameDrops, checks = crazySpinChecks,
            sampleSeconds = crazySpinStarted == 0f ? 0f : Time.realtimeSinceStartup - crazySpinStarted,
            frames = times.Count, p50Ms = ProjectileCasePercentile(times, .5f), p95Ms = ProjectileCasePercentile(times, .95f),
            p99Ms = ProjectileCasePercentile(times, .99f), maximumMs = times.Count == 0 ? 0f : times[times.Count - 1],
            framesOver50 = over50, framesOver100 = over100, gc0 = gcFirst < 0 ? 0 : gcLast - gcFirst,
            arenaRequested = instanceArenaRequested, arenaIdentityOk = instanceArenaIdentityOk, arenaEntrance = instanceArenaEntrance,
            arenaIdentity = instanceArenaIdentity, arenaLayoutHash = instanceArenaLayoutHash,
            arenaRoomIndex = instanceArenaRoomIndex, arenaPrototypeIndex = instanceArenaPrototypeIndex,
            fixtureHealth = 1000f, collisionAndDamageUnmodified = true, nativeEffectsUnmodified = true,
            boundary = "Configured exact normal root and real default_novfx resources; original root handles every Fire/Wait. Performance has no detailed motion rows. Actual source/world backlog and native object endings, not root completion used as projectile death. Tester judges only #32 original conditions." };
        fsData data; new fsSerializer().TrySerialize(evidence, out data);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(data));
    }
}
