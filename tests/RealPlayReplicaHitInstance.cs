// tests/RealPlayReplicaHitInstance.cs
// #312 前置：客机侧“敌方弹丸副本是否打到本地玩家”的可重复观察夹具。
//
// 只做一件事：主机在确定性空场地里生成一个真实 AIActor，用它的真实 AIBulletBank 朝客机
// 本地玩家所在的固定点生成 6 发近距离弹丸（同一 (-1,0) 方向，每 8 帧 1 发）和 3 发常规
// 距离弹丸（-3 距离，只作 coverage 行，不作判据）；客机侧用 Harmony 只读地记录
// Projectile.HandleDamage 是否以副本身份打到本地 PlayerController，并在窗口结束时比较
// 本地 HealthHaver 的实际血量。判据是“血量真的下降 + 命中对象是产品 remoteProjectileIds
// 里的副本”，不是帧数，也不是弹丸可见。
//
// 候选形态：ETGM_REPLICA_NO_PROJECTILE=1（只在客机进程注入，由 wrapper 的
// -Candidate enabled-false 选择）会让副本 Projectile.enabled=false、specRigidbody 保留。
// 夹具在命中的那一刻同时记录 projectile.enabled / specRigidbody.enabled / activeInHierarchy，
// 所以“命中时开关确实关着”和“是否仍然掉血”出现在同一份回执里，不需要另开窗口。
//
// 边界：
//   * 不改 src/、不改产品伤害/碰撞/权限逻辑，不改正式角色配置；
//   * 只为观察窗口把本进程 PlayerController 的血量一次性提高到 1000（ETGM_FIXTURE_HEALTH
//     + ETGM_FIXTURE_HEALTH_ONESHOT=1，由 wrapper 设置），teardown 恢复；
//   * 只生成自己拥有的一个 AIActor 和九发弹丸，teardown 销毁自己生成的对象；
//   * 主机端也记录，但“客机受击成立”只由 B 端证据判定；近距离桶是判据，远距离三发是 coverage。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string ReplicaHitInstanceId = "replica-hit-regression";
    // BulletShotgunMan: the same vanilla enemy already used by the #36 red-shotgun entry. If the
    // exact GUID is unavailable, ReplicaHitResolveEnemyPrefab falls back to the live EnemyDatabase.
    private const string ReplicaHitEnemyGuid = "01972dee89fc4404a5c408d50007dad5";
    private const float ReplicaHitClientOffsetX = 4f;
    private const float ReplicaHitSpawnOffsetX = -3f;
    // Fixture projectile speed. The 2026-10-24 baseline window showed the client materialising the
    // six point-blank replicas already past the player (first sighting x=36.24..39.04 vs player
    // x=35.75, i.e. 0.19-0.54 s of travel before the first observation), so a speed-8 bullet fired
    // one unit away can cross the player before its replica exists. 0.5 u/s makes the same one-unit
    // near lane take 2 s and leaves the replica in front of the player even with that lag.
    // Both arms, both buckets and both distances use this one value; no product value is touched.
    private const float ReplicaHitSpeed = 0.5f;
    // The verdict bucket: six point-blank shots on one axis, one every 8 frames. The three
    // -3-unit shots stay as coverage rows only; they are never a pass/fail input.
    private const int ReplicaHitNearShots = 6;
    private const int ReplicaHitNearFrameGap = 8;
    private const float ReplicaHitNearSpawnOffsetX = -1f;
    private const int ReplicaHitFarShots = 3;
    private const int ReplicaHitFarFrameGap = 8;

    private bool ReplicaHitMode { get { return projectileInstanceId == ReplicaHitInstanceId; } }

    [Serializable]
    private sealed class ReplicaHitEvent
    {
        public int frame;
        public float seconds;
        public uint worldId;
        public bool replica;
        // "near" / "far" come from the host's own world-id -> bucket table (A-replica-hit-buckets.tsv);
        // "unknown" means the client saw a replica id the host never classified.
        public string bucket;
        public string projectile, owner;
        // Component state at the instant of the hit: this is the candidate-switch receipt.
        public bool enabled, specRigidbodyEnabled, active;
        public float healthBefore, healthAfter;
    }

    private PlayerController replicaHitPlayer;
    private AIActor replicaHitEnemy;
    private string replicaHitEnemyName, replicaHitBulletName;
    private bool replicaHitDiagnosticsInstalled;
    private bool replicaHitArenaOk;
    private bool replicaHitEnemyRegistered;
    private bool replicaHitDamageObserved;
    private bool replicaHitValidated, replicaHitPassed;
    private int replicaHitCreated, replicaHitAllEvents, replicaHitRemoteEvents;
    private float replicaHitHealthBefore = -1f, replicaHitHealthAfter = -1f, replicaHitHealthMinimum = -1f;
    private float replicaHitWindowSeconds;
    private Vector2 replicaHitClientCenter;
    private bool replicaHitBulletHitsPlayers;
    private float replicaHitBulletPrefabSpeed, replicaHitBulletDamage;
    private string replicaHitBulletPrefabName;
    private float replicaHitNextDiagnostic;
    private readonly Dictionary<uint, Projectile> replicaHitRemoteObjects = new Dictionary<uint, Projectile>();
    private ReplicaHitEvent replicaHitLastEvent;
    private readonly List<Projectile> replicaHitCreatedProjectiles = new List<Projectile>();
    private readonly List<uint> replicaHitHostIds = new List<uint>();
    private readonly List<uint> replicaHitRemoteIds = new List<uint>();
    private readonly List<uint> replicaHitExpectedIds = new List<uint>();
    private readonly List<ReplicaHitEvent> replicaHitEvents = new List<ReplicaHitEvent>();
    private AIBulletBank replicaHitBank;
    private int replicaHitNearCreated, replicaHitFarCreated;
    private readonly List<Projectile> replicaHitNearProjectiles = new List<Projectile>();
    private readonly List<Projectile> replicaHitFarProjectiles = new List<Projectile>();
    private readonly Dictionary<uint, string> replicaHitHostBuckets = new Dictionary<uint, string>();
    private readonly Dictionary<uint, string> replicaHitBuckets = new Dictionary<uint, string>();

    // Installed from InstallProjectileInstanceDiagnostics before any gameplay projectile exists.
    private void InstallReplicaHitDiagnostics(Harmony observation)
    {
        if (!ReplicaHitMode || replicaHitDiagnosticsInstalled) return;
        try
        {
            MethodInfo target = AccessTools.Method(typeof(Projectile), "HandleDamage",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider), typeof(bool).MakeByRefType(),
                    typeof(PlayerController), typeof(bool) });
            MethodInfo prefix = typeof(RealPlayProbe).GetMethod("ReplicaHitDamagePrefix",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo postfix = typeof(RealPlayProbe).GetMethod("ReplicaHitDamagePostfix",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (target == null || prefix == null || postfix == null)
                throw new MissingMethodException("Projectile.HandleDamage or replica-hit hooks");
            observation.Patch(target, prefix: new HarmonyMethod(prefix), postfix: new HarmonyMethod(postfix));
            replicaHitDiagnosticsInstalled = true;
            Log("REPLICA-HIT instrumentation installed target=Projectile.HandleDamage owner=realplay-probe");
        }
        catch (Exception e)
        {
            replicaHitDiagnosticsInstalled = false;
            Log("REPLICA-HIT instrumentation FAILED " + e.GetType().Name + ": " + e.Message);
        }
    }

    public static void ReplicaHitDamagePrefix(Projectile __instance, PlayerController player)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.ReplicaHitMode || __instance == null || player == null) return;
        probe.RecordReplicaHit(__instance, player, true);
    }

    public static void ReplicaHitDamagePostfix(Projectile __instance, PlayerController player)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.ReplicaHitMode || __instance == null || player == null) return;
        probe.RecordReplicaHit(__instance, player, false);
    }

    private void RecordReplicaHit(Projectile projectile, PlayerController player, bool before)
    {
        if (player == null || player.healthHaver == null) return;
        if (!before)
        {
            if (replicaHitLastEvent != null)
                replicaHitLastEvent.healthAfter = player.healthHaver.GetCurrentHealth();
            return;
        }
        uint worldId;
        bool replica = TryReplicaHitRemoteId(projectile, out worldId);
        ReplicaHitEvent row = new ReplicaHitEvent();
        row.frame = Time.frameCount;
        row.seconds = Time.realtimeSinceStartup;
        row.worldId = worldId;
        row.replica = replica;
        row.bucket = replica ? ReplicaHitBucketOf(worldId) : "-";
        row.projectile = projectile.name;
        try { row.owner = projectile.Owner == null ? "-" : projectile.Owner.name; }
        catch (Exception) { row.owner = "-"; }
        row.enabled = projectile.enabled;
        row.specRigidbodyEnabled = projectile.specRigidbody != null && projectile.specRigidbody.enabled;
        row.active = projectile.gameObject.activeInHierarchy;
        row.healthBefore = player.healthHaver.GetCurrentHealth();
        row.healthAfter = row.healthBefore;
        replicaHitAllEvents++;
        if (replica) replicaHitRemoteEvents++;
        if (replicaHitEvents.Count < 64) replicaHitEvents.Add(row);
        replicaHitLastEvent = row;
        if (replica)
            Log("REPLICA-HIT event role=" + role + " frame=" + row.frame.ToString(CultureInfo.InvariantCulture)
                + " replica=1 worldId=" + worldId.ToString(CultureInfo.InvariantCulture)
                + " bucket=" + row.bucket + " projectile=" + row.projectile + " owner=" + row.owner
                + " enabled=" + row.enabled + " srbEnabled=" + row.specRigidbodyEnabled
                + " active=" + row.active
                + " health=" + row.healthBefore.ToString("F3", CultureInfo.InvariantCulture));
        else
            Log("REPLICA-HIT event role=" + role + " frame=" + row.frame.ToString(CultureInfo.InvariantCulture)
                + " replica=0 projectile=" + row.projectile + " owner=" + row.owner);
    }

    private bool TryReplicaHitRemoteId(Projectile projectile, out uint worldId)
    {
        worldId = 0u;
        try
        {
            if (mod == null || projectile == null) return false;
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "remoteProjectileIds");
            IDictionary table = field == null ? null : field.GetValue(mod) as IDictionary;
            if (table == null || !table.Contains(projectile)) return false;
            worldId = Convert.ToUInt32(table[projectile], CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception) { return false; }
    }

    private string ReplicaHitBucketOf(uint worldId)
    {
        string bucket;
        if (replicaHitBuckets.TryGetValue(worldId, out bucket)) return bucket;
        if (replicaHitHostBuckets.TryGetValue(worldId, out bucket)) return bucket;
        return "unknown";
    }

    private bool ReplicaHitIsNear(Projectile projectile)
    {
        for (int i = 0; i < replicaHitNearProjectiles.Count; i++)
            if (ReferenceEquals(replicaHitNearProjectiles[i], projectile)) return true;
        return false;
    }

    private bool ReplicaHitIsFar(Projectile projectile)
    {
        for (int i = 0; i < replicaHitFarProjectiles.Count; i++)
            if (ReferenceEquals(replicaHitFarProjectiles[i], projectile)) return true;
        return false;
    }

    private int ReplicaHitBucketHitCount(string bucket)
    {
        int count = 0;
        for (int i = 0; i < replicaHitEvents.Count; i++)
        {
            ReplicaHitEvent row = replicaHitEvents[i];
            if (row.replica && string.Equals(row.bucket, bucket, StringComparison.Ordinal)) count++;
        }
        return count;
    }

    private int ReplicaHitUnknownBucketHitCount()
    {
        return ReplicaHitBucketHitCount("unknown");
    }

    private uint[] ReplicaHitHitWorldIds()
    {
        List<uint> ids = new List<uint>();
        for (int i = 0; i < replicaHitEvents.Count; i++)
            if (replicaHitEvents[i].replica && !ids.Contains(replicaHitEvents[i].worldId))
                ids.Add(replicaHitEvents[i].worldId);
        return ids.ToArray();
    }

    private void ReplicaHitSnapshotHostIds()
    {
        if (role != "A" || mod == null) return;
        try
        {
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "hostProjectileIds");
            IDictionary table = field == null ? null : field.GetValue(mod) as IDictionary;
            if (table == null) return;
            foreach (DictionaryEntry entry in table)
            {
                Projectile projectile = entry.Key as Projectile;
                if (projectile == null || !ReplicaHitIsOurs(projectile)) continue;
                uint id = Convert.ToUInt32(entry.Value, CultureInfo.InvariantCulture);
                if (!replicaHitHostIds.Contains(id)) replicaHitHostIds.Add(id);
                string bucket = ReplicaHitIsNear(projectile) ? "near" : (ReplicaHitIsFar(projectile) ? "far" : "unknown");
                if (bucket != "unknown" || !replicaHitHostBuckets.ContainsKey(id))
                    replicaHitHostBuckets[id] = bucket;
            }
        }
        catch (Exception) { }
    }

    private void ReplicaHitWriteBuckets()
    {
        if (role != "A") return;
        string[] lines = new string[replicaHitHostIds.Count];
        for (int i = 0; i < replicaHitHostIds.Count; i++)
        {
            uint id = replicaHitHostIds[i];
            string bucket;
            if (!replicaHitHostBuckets.TryGetValue(id, out bucket)) bucket = "unknown";
            lines[i] = id.ToString(CultureInfo.InvariantCulture) + "\t" + bucket;
        }
        File.WriteAllLines(Path.Combine(root, "A-replica-hit-buckets.tsv"), lines);
    }

    private bool ReplicaHitIsOurs(Projectile projectile)
    {
        for (int i = 0; i < replicaHitCreatedProjectiles.Count; i++)
            if (ReferenceEquals(replicaHitCreatedProjectiles[i], projectile)) return true;
        return false;
    }

    private void ReplicaHitSnapshotRemoteIds()
    {
        if (role != "B" || mod == null) return;
        try
        {
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "remoteProjectileIds");
            IDictionary table = field == null ? null : field.GetValue(mod) as IDictionary;
            if (table == null) return;
            foreach (DictionaryEntry entry in table)
            {
                uint id = Convert.ToUInt32(entry.Value, CultureInfo.InvariantCulture);
                if (!replicaHitRemoteIds.Contains(id))
                {
                    replicaHitRemoteIds.Add(id);
                    Projectile projectile = entry.Key as Projectile;
                    if (projectile != null)
                    {
                        replicaHitRemoteObjects[id] = projectile;
                        Log("REPLICA-HIT remote id=" + id.ToString(CultureInfo.InvariantCulture)
                            + " projectile=" + projectile.name
                            + " pos=" + Vec((Vector2)projectile.transform.position)
                            + " center=" + Vec(projectile.specRigidbody != null ? projectile.specRigidbody.UnitCenter : Vector2.zero)
                            + " vel=" + Vec(projectile.specRigidbody != null ? projectile.specRigidbody.Velocity : Vector2.zero)
                            + " collidesPlayer=" + projectile.collidesWithPlayer
                            + " enabled=" + projectile.enabled
                            + " active=" + projectile.gameObject.activeInHierarchy
                            + " srbEnabled=" + (projectile.specRigidbody != null && projectile.specRigidbody.enabled)
                            + " flags=" + ReplicaHitProjectileFlags(projectile));
                    }
                }
            }
        }
        catch (Exception) { }
    }

    private string ReplicaHitProjectileFlags(Projectile projectile)
    {
        if (projectile == null || projectile.specRigidbody == null) return "-";
        try
        {
            string text = "collideTile=" + projectile.specRigidbody.CollideWithTileMap;
            for (int i = 0; i < projectile.specRigidbody.PixelColliders.Count; i++)
            {
                PixelCollider collider = projectile.specRigidbody.PixelColliders[i];
                if (collider == null) continue;
                text += ";c" + i + "=enabled:" + collider.Enabled + ",ignore:" + collider.CollisionLayerIgnoreOverride;
            }
            return text;
        }
        catch (Exception e) { return "unavailable:" + e.GetType().Name; }
    }

    private void ReplicaHitObserveFrame()
    {
        if (!ReplicaHitMode) return;
        if (replicaHitPlayer != null && replicaHitPlayer.healthHaver != null)
        {
            float health = replicaHitPlayer.healthHaver.GetCurrentHealth();
            if (replicaHitHealthBefore < 0f) replicaHitHealthBefore = health;
            replicaHitHealthAfter = health;
            if (replicaHitHealthMinimum < 0f || health < replicaHitHealthMinimum)
                replicaHitHealthMinimum = health;
            if (health < replicaHitHealthBefore) replicaHitDamageObserved = true;
        }
        ReplicaHitSnapshotRemoteIds();
        ReplicaHitSnapshotHostIds();
        float now = Time.realtimeSinceStartup;
        if (now >= replicaHitNextDiagnostic)
        {
            replicaHitNextDiagnostic = now + 2f;
            if (replicaHitPlayer != null)
                Log("REPLICA-HIT sample role=" + role + " playerCenter="
                    + Vec(replicaHitPlayer.specRigidbody != null ? replicaHitPlayer.specRigidbody.UnitCenter : Vector2.zero)
                    + " health=" + (replicaHitPlayer.healthHaver == null ? "-" : replicaHitPlayer.healthHaver.GetCurrentHealth().ToString("F3", CultureInfo.InvariantCulture)));
            if (role == "B")
            {
                foreach (KeyValuePair<uint, Projectile> pair in replicaHitRemoteObjects)
                {
                    Projectile projectile = pair.Value;
                    if (projectile == null) continue;
                    Log("REPLICA-HIT sample id=" + pair.Key.ToString(CultureInfo.InvariantCulture)
                        + " pos=" + Vec((Vector2)projectile.transform.position)
                        + " center=" + Vec(projectile.specRigidbody != null ? projectile.specRigidbody.UnitCenter : Vector2.zero)
                        + " vel=" + Vec(projectile.specRigidbody != null ? projectile.specRigidbody.Velocity : Vector2.zero)
                        + " health=" + (replicaHitPlayer.healthHaver == null ? "-" : replicaHitPlayer.healthHaver.GetCurrentHealth().ToString("F3", CultureInfo.InvariantCulture)));
                }
            }
            else
            {
                for (int i = 0; i < replicaHitCreatedProjectiles.Count; i++)
                {
                    Projectile projectile = replicaHitCreatedProjectiles[i];
                    if (projectile == null) continue;
                    Log("REPLICA-HIT sample host id=" + i.ToString(CultureInfo.InvariantCulture)
                        + " pos=" + Vec((Vector2)projectile.transform.position)
                        + " vel=" + Vec(projectile.specRigidbody != null ? projectile.specRigidbody.Velocity : Vector2.zero));
                }
            }
        }
    }

    private IEnumerator ReplicaHitChecks()
    {
        projectileInstanceIssue = 312;
        replicaHitWindowSeconds = 12f;
        int requestedSeconds;
        if (int.TryParse(Arg("-etgm-projectile-seconds"), NumberStyles.Integer, CultureInfo.InvariantCulture, out requestedSeconds)
            && requestedSeconds > 0) replicaHitWindowSeconds = requestedSeconds;
        replicaHitPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(replicaHitPlayer != null && replicaHitPlayer.healthHaver != null
            && replicaHitPlayer.specRigidbody != null && replicaHitPlayer.CurrentRoom != null
            && replicaHitPlayer.CurrentRoom.area != null, "NOT_OBSERVED",
            "replica-hit regression has a native local player and room");
        PlayerController player = replicaHitPlayer;
        RoomHandler room = player.CurrentRoom;
        bool healthAdjusted = false;
        try
        {
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            int roomIndex = -1, prototypeIndex = -1;
            replicaHitArenaOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out arenaProblem,
                out roomIndex, out prototypeIndex);
            instanceArenaIdentityOk = replicaHitArenaOk;
            instanceArenaProblem = arenaProblem;
            instanceArenaRoomIndex = roomIndex;
            instanceArenaPrototypeIndex = prototypeIndex;
            instanceArenaEntrance = replicaHitArenaOk && ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = replicaHitArenaOk ? ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype) : "-";
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            InstanceFatal(replicaHitArenaOk, "FAIL_ARENA",
                "replica-hit regression runs in the generated fixture arena: " + (arenaProblem ?? "identity verified"));
            InstanceFatal(replicaHitDiagnosticsInstalled, "NOT_OBSERVED",
                "replica-hit HandleDamage instrumentation installed");

            RequestFixtureHealth();
            healthAdjusted = true;
            replicaHitHealthBefore = player.healthHaver.GetCurrentHealth();
            replicaHitHealthMinimum = replicaHitHealthBefore;
            InstanceFatal(replicaHitHealthBefore > 0f && !player.healthHaver.PreventAllDamage,
                "NOT_OBSERVED", "replica-hit local player keeps normal damage authority");

            Vector2 center = room.area.UnitCenter;
            Vector2 spot = center + new Vector2(role == "A" ? -ReplicaHitClientOffsetX : ReplicaHitClientOffsetX, 0f);
            player.WarpToPoint(spot, false, true);
            float settleUntil = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < settleUntil
                && (player.IsFalling || Vector2.Distance(player.specRigidbody.UnitCenter, spot) > 1.5f))
                yield return null;
            yield return new WaitForSeconds(0.5f);
            replicaHitClientCenter = ReplicaHitPlayerHitCenter(player);
            File.WriteAllText(Path.Combine(root, role + "-replica-hit-center.tsv"),
                replicaHitClientCenter.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + replicaHitClientCenter.y.ToString("R", CultureInfo.InvariantCulture));
            Log("REPLICA-HIT position role=" + role + " center=" + Vec(replicaHitClientCenter));
            yield return Barrier("replica-hit-position");

            if (role == "A") replicaHitClientCenter = ReplicaHitReadClientCenter();
            if (role == "A")
            {
                string why;
                AIActor prefab = ReplicaHitResolveEnemyPrefab(out why);
                InstanceFatal(prefab != null, "NOT_OBSERVED", "replica-hit enemy prefab resolves: " + why);
                Vector2 enemySpot = replicaHitClientCenter + new Vector2(4f, 0f);
                replicaHitEnemy = AIActor.Spawn(prefab, enemySpot, room, false,
                    AIActor.AwakenAnimationType.Default, false);
                InstanceFatal(replicaHitEnemy != null && replicaHitEnemy.bulletBank != null,
                    "NOT_OBSERVED", "replica-hit enemy actor and real bullet bank spawned");
                replicaHitEnemyName = replicaHitEnemy.name;
                if (replicaHitEnemy.behaviorSpeculator != null) replicaHitEnemy.behaviorSpeculator.enabled = false;
                if (replicaHitEnemy.aiShooter != null) replicaHitEnemy.aiShooter.enabled = false;
                replicaHitEnemy.State = AIActor.ActorState.Normal;
                replicaHitEnemy.IsGone = false;
                Log("REPLICA-HIT enemy name=" + replicaHitEnemyName + " guid=" + replicaHitEnemy.EnemyGuid
                    + " at=" + Vec(enemySpot) + " bank=" + replicaHitEnemy.bulletBank.name);
            }
            yield return Barrier("replica-hit-enemy");

            if (role == "A")
            {
                float registerUntil = Time.realtimeSinceStartup + 5f;
                while (!replicaHitEnemyRegistered && Time.realtimeSinceStartup < registerUntil)
                {
                    replicaHitEnemyRegistered = ReplicaHitEnemyRegistered();
                    if (!replicaHitEnemyRegistered) yield return null;
                }
                Check(replicaHitEnemyRegistered, "replica-hit enemy entered the product enemy table");
                yield return new WaitForSeconds(0.5f);
                yield return ReplicaHitFireVolley();
                float idUntil = Time.realtimeSinceStartup + 1f;
                while (replicaHitHostIds.Count == 0 && Time.realtimeSinceStartup < idUntil)
                {
                    ReplicaHitSnapshotHostIds();
                    yield return null;
                }
                ReplicaHitSnapshotHostIds();
                File.WriteAllLines(Path.Combine(root, "A-replica-hit-worldids.tsv"),
                    ReplicaHitHostIdsText(replicaHitHostIds));
                ReplicaHitWriteBuckets();
                Log("REPLICA-HIT fired created=" + replicaHitCreated.ToString(CultureInfo.InvariantCulture)
                    + " nearCreated=" + replicaHitNearCreated.ToString(CultureInfo.InvariantCulture)
                    + " farCreated=" + replicaHitFarCreated.ToString(CultureInfo.InvariantCulture)
                    + " hostIds=" + replicaHitHostIds.Count.ToString(CultureInfo.InvariantCulture));
            }
            yield return Barrier("replica-hit-fired");
            if (role == "B") ReplicaHitReadExpectedIds();

            float until = Time.realtimeSinceStartup + replicaHitWindowSeconds;
            while (Time.realtimeSinceStartup < until)
            {
                ReplicaHitObserveFrame();
                yield return null;
            }
            ReplicaHitObserveFrame();
            yield return Barrier("replica-hit-window");

            if (role == "A")
            {
                InstanceCheck(replicaHitCreated >= 1, "replica-hit host created the real enemy volley", "NOT_OBSERVED");
                InstanceCheck(replicaHitNearCreated >= ReplicaHitNearShots,
                    "replica-hit host fired six near-bucket projectiles", "NOT_OBSERVED");
                InstanceCheck(replicaHitFarCreated == ReplicaHitFarShots,
                    "replica-hit host fired the three far coverage projectiles", "NOT_OBSERVED");
                InstanceCheck(replicaHitHostIds.Count >= 1, "replica-hit host registered a product world id", "NOT_OBSERVED");
            }
            else
            {
                InstanceCheck(replicaHitRemoteIds.Count >= 1, "replica-hit client received a product remote projectile", "NOT_OBSERVED");
                InstanceCheck(ReplicaHitBucketHitCount("near") >= 1,
                    "near-bucket replica projectile hit the local player", "FAIL_NO_REPLICA_HIT");
                InstanceCheck(replicaHitDamageObserved, "local player health actually decreased", "FAIL_NO_PLAYER_DAMAGE");
                InstanceCheck(replicaHitEvents.Count > 0, "replica-hit evidence recorded at least one hit event", "NOT_OBSERVED");
            }
            // The far bucket is recorded (coverage) but never checked: three misses are the known
            // baseline behaviour and this fixture does not explain them.
            replicaHitValidated = replicaHitArenaOk && replicaHitDiagnosticsInstalled
                && (role == "A" ? replicaHitEnemy != null : replicaHitPlayer != null);
            replicaHitPassed = instanceFailures == 0;
            if (instanceStatus == null)
                instanceStatus = replicaHitPassed ? "OBSERVED_REVIEW_REQUIRED" : "FAIL_OR_INTERRUPTED";
            WriteReplicaHitEvidence(instanceStatus);
            yield return Barrier("replica-hit-evidence");
            WriteReplicaHitEvidence(instanceStatus);
            // A hit/damage check failure is a verdict input, not a broken window: the receipt decides
            // PASS/FAIL/UNVERIFIABLE. Only the structural InstanceFatal paths abort the run earlier.
            Log("REPLICA-HIT checks role=" + role + " failures=" + instanceFailures.ToString(CultureInfo.InvariantCulture)
                + " first=" + (instanceFirstFailure == null ? "-" : instanceFirstFailure));
            yield return Barrier("replica-hit-complete");
        }
        finally
        {
            try
            {
                if (replicaHitEnemy != null)
                {
                    UnityEngine.Object.Destroy(replicaHitEnemy.gameObject);
                    replicaHitEnemy = null;
                }
                if (healthAdjusted && fixtureHealthArmed) fixtureHealthRestored = InstanceRestoreFixtureHealth();
                if (instanceStatus == null) instanceStatus = instanceFailures == 0
                    ? "OBSERVED_REVIEW_REQUIRED" : "FAIL_OR_INTERRUPTED";
                WriteReplicaHitEvidence(instanceStatus);
            }
            finally
            {
                replicaHitCreatedProjectiles.Clear();
            }
        }
    }

    // The body's specRigidbody.UnitCenter is not the damageable box: in both 2026-10-24 baseline
    // windows a y=0 lane at body center crossed the player without a hit, while the y=+0.2 lane hit.
    // Aim the lane at the real PlayerHitBox collider center instead, and log every candidate collider
    // so the aim is auditable from the same receipt. Read-only: no collider is moved or resized.
    private Vector2 ReplicaHitPlayerHitCenter(PlayerController player)
    {
        if (player == null || player.specRigidbody == null) return Vector2.zero;
        Vector2 fallback = player.specRigidbody.UnitCenter;
        Vector2 hitCenter = fallback;
        bool found = false;
        try
        {
            if (player.specRigidbody.PixelColliders != null)
            {
                for (int i = 0; i < player.specRigidbody.PixelColliders.Count; i++)
                {
                    PixelCollider collider = player.specRigidbody.PixelColliders[i];
                    if (collider == null) continue;
                    Log("REPLICA-HIT player-collider role=" + role + " index=" + i.ToString(CultureInfo.InvariantCulture)
                        + " layer=" + collider.CollisionLayer + " center=" + Vec(collider.UnitCenter)
                        + " size=" + collider.Width.ToString(CultureInfo.InvariantCulture) + "x"
                        + collider.Height.ToString(CultureInfo.InvariantCulture) + " enabled=" + collider.Enabled);
                    if (!found && collider.CollisionLayer == CollisionLayer.PlayerHitBox)
                    {
                        hitCenter = collider.UnitCenter;
                        found = true;
                    }
                }
            }
        }
        catch (Exception e) { Log("REPLICA-HIT player-collider FAILED " + e.GetType().Name); }
        Log("REPLICA-HIT aim-center role=" + role + " body=" + Vec(fallback) + " hit=" + Vec(hitCenter)
            + " source=" + (found ? "player-hit-box" : "body-fallback"));
        return found ? hitCenter : fallback;
    }

    private Vector2 ReplicaHitReadClientCenter()
    {
        string path = Path.Combine(root, "B-replica-hit-center.tsv");
        Check(File.Exists(path), "replica-hit client center file exists");
        string[] parts = File.ReadAllText(path).Trim().Split('\t');
        Check(parts.Length == 2, "replica-hit client center file has two columns");
        return new Vector2(float.Parse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture),
            float.Parse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture));
    }

    private AIActor ReplicaHitResolveEnemyPrefab(out string why)
    {
        why = "guid";
        try
        {
            AIActor exact = EnemyDatabase.GetOrLoadByGuid(ReplicaHitEnemyGuid);
            if (exact != null && exact.bulletBank != null) return exact;
        }
        catch (Exception) { }
        why = "database-fallback";
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.name)) continue;
            string name = entry.name.ToLowerInvariant();
            if (name.IndexOf("shotgun", StringComparison.Ordinal) < 0
                && name.IndexOf("bulletman", StringComparison.Ordinal) < 0) continue;
            try
            {
                AIActor prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid);
                if (prefab != null && prefab.bulletBank != null && prefab.healthHaver != null)
                {
                    why = "database:" + entry.name;
                    return prefab;
                }
            }
            catch (Exception) { }
        }
        why = "none";
        return null;
    }

    private bool ReplicaHitEnemyRegistered()
    {
        if (mod == null || replicaHitEnemy == null) return false;
        try
        {
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "enemyStates");
            IDictionary table = field == null ? null : field.GetValue(mod) as IDictionary;
            if (table == null) return false;
            foreach (DictionaryEntry entry in table)
            {
                object state = entry.Value;
                if (state == null) continue;
                AIActor actor = Member<AIActor>(state, "actor");
                if (ReferenceEquals(actor, replicaHitEnemy)) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    // Near volley first (the verdict bucket), then the three far coverage shots. Every shot is a
    // real AIBulletBank creation with the fixture's speed; only the spawn point and the frame gap
    // differ, so the two arms run the same volley.
    private IEnumerator ReplicaHitFireVolley()
    {
        AIBulletBank bank = replicaHitEnemy == null ? null : replicaHitEnemy.bulletBank;
        replicaHitBank = bank;
        Check(bank != null && bank.Bullets != null && bank.Bullets.Count > 0,
            "replica-hit enemy bank has entries");
        string bulletName = null;
        string firstBulletName = null;
        Projectile selectedPrefab = null;
        for (int i = 0; i < bank.Bullets.Count; i++)
        {
            AIBulletBank.Entry entry = bank.Bullets[i];
            if (entry == null || entry.BulletObject == null || string.IsNullOrEmpty(entry.Name)) continue;
            Projectile prefab = entry.BulletObject.GetComponent<Projectile>();
            if (prefab == null || prefab.baseData == null || prefab.baseData.damage <= 0f) continue;
            if (firstBulletName == null) firstBulletName = entry.Name;
            // Prefer the bank entry that really collides with the player; never write the flag.
            if (prefab.collidesWithPlayer) { bulletName = entry.Name; selectedPrefab = prefab; break; }
        }
        if (bulletName == null) bulletName = firstBulletName;
        if (selectedPrefab == null)
        {
            for (int i = 0; i < bank.Bullets.Count; i++)
            {
                AIBulletBank.Entry entry = bank.Bullets[i];
                if (entry == null || entry.Name != bulletName || entry.BulletObject == null) continue;
                selectedPrefab = entry.BulletObject.GetComponent<Projectile>();
                break;
            }
        }
        Check(bulletName != null, "replica-hit enemy bank has a real projectile prefab");
        replicaHitBulletName = bulletName;
        if (selectedPrefab != null)
        {
            replicaHitBulletPrefabName = selectedPrefab.name;
            replicaHitBulletHitsPlayers = selectedPrefab.collidesWithPlayer;
            replicaHitBulletPrefabSpeed = selectedPrefab.baseData == null ? -1f : selectedPrefab.baseData.speed;
            replicaHitBulletDamage = selectedPrefab.baseData == null ? -1f : selectedPrefab.baseData.damage;
        }
        Log("REPLICA-HIT prefab name=" + replicaHitBulletPrefabName
            + " collidesPlayer=" + replicaHitBulletHitsPlayers
            + " speed=" + replicaHitBulletPrefabSpeed.ToString("F3", CultureInfo.InvariantCulture)
            + " damage=" + replicaHitBulletDamage.ToString("F3", CultureInfo.InvariantCulture));
        for (int i = 0; i < ReplicaHitNearShots; i++)
        {
            Vector2 spawn = replicaHitClientCenter + new Vector2(ReplicaHitNearSpawnOffsetX, 0f);
            ReplicaHitSpawnShot(spawn, "near", i);
            yield return ReplicaHitFrames(ReplicaHitNearFrameGap);
        }
        for (int i = 0; i < ReplicaHitFarShots; i++)
        {
            // Coverage only: the same three -3-unit lanes as the earlier baseline.
            Vector2 spawn = replicaHitClientCenter + new Vector2(ReplicaHitSpawnOffsetX, (i - 1) * 0.2f);
            ReplicaHitSpawnShot(spawn, "far", i);
            yield return ReplicaHitFrames(ReplicaHitFarFrameGap);
        }
        replicaHitCreated = replicaHitNearCreated + replicaHitFarCreated;
        Log("REPLICA-HIT volley nearCreated=" + replicaHitNearCreated.ToString(CultureInfo.InvariantCulture)
            + " farCreated=" + replicaHitFarCreated.ToString(CultureInfo.InvariantCulture)
            + " nearGap=" + ReplicaHitNearFrameGap.ToString(CultureInfo.InvariantCulture)
            + " farGap=" + ReplicaHitFarFrameGap.ToString(CultureInfo.InvariantCulture));
        InstanceFatal(replicaHitCreated >= 1, "NOT_OBSERVED", "replica-hit host spawned a real enemy projectile");
    }

    private IEnumerator ReplicaHitFrames(int count)
    {
        for (int i = 0; i < count; i++) yield return null;
    }

    private bool ReplicaHitSpawnShot(Vector2 spawn, string bucket, int ordinal)
    {
        try
        {
            float direction = BraveMathCollege.Atan2Degrees(replicaHitClientCenter - spawn);
            GameObject go = replicaHitBank.CreateProjectileFromBank(spawn, direction, replicaHitBulletName, null, true, true, false);
            if (go == null) return false;
            Projectile projectile = go.GetComponent<Projectile>();
            if (projectile == null) return false;
            projectile.SetOwnerSafe(replicaHitEnemy, replicaHitEnemy.GetActorName());
            projectile.Speed = ReplicaHitSpeed;
            projectile.SendInDirection(new Vector2(1f, 0f), false, false);
            replicaHitCreatedProjectiles.Add(projectile);
            if (string.Equals(bucket, "near", StringComparison.Ordinal))
            {
                replicaHitNearCreated++;
                replicaHitNearProjectiles.Add(projectile);
            }
            else
            {
                replicaHitFarCreated++;
                replicaHitFarProjectiles.Add(projectile);
            }
            Log("REPLICA-HIT spawn bucket=" + bucket
                + " ordinal=" + ordinal.ToString(CultureInfo.InvariantCulture)
                + " at=" + Vec(spawn) + " collidesPlayer=" + projectile.collidesWithPlayer
                + " speed=" + projectile.Speed.ToString("F3", CultureInfo.InvariantCulture)
                + " vel=" + Vec(projectile.specRigidbody != null ? projectile.specRigidbody.Velocity : Vector2.zero));
            return true;
        }
        catch (Exception e)
        {
            Log("REPLICA-HIT spawn-exception bucket=" + bucket + " " + e.GetType().Name + ": " + e.Message);
            return false;
        }
    }

    private string[] ReplicaHitHostIdsText(List<uint> ids)
    {
        string[] lines = new string[ids.Count];
        for (int i = 0; i < ids.Count; i++)
            lines[i] = ids[i].ToString(CultureInfo.InvariantCulture);
        return lines;
    }

    private void ReplicaHitReadExpectedIds()
    {
        string path = Path.Combine(root, "A-replica-hit-worldids.tsv");
        if (!File.Exists(path)) return;
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            uint id;
            if (uint.TryParse(lines[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                && !replicaHitExpectedIds.Contains(id)) replicaHitExpectedIds.Add(id);
        }
        Log("REPLICA-HIT expectedIds=" + replicaHitExpectedIds.Count.ToString(CultureInfo.InvariantCulture));
        string bucketPath = Path.Combine(root, "A-replica-hit-buckets.tsv");
        if (File.Exists(bucketPath))
        {
            string[] bucketLines = File.ReadAllLines(bucketPath);
            for (int i = 0; i < bucketLines.Length; i++)
            {
                string[] parts = bucketLines[i].Split('\t');
                if (parts.Length != 2) continue;
                uint id;
                if (uint.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                    replicaHitBuckets[id] = parts[1].Trim();
            }
        }
        Log("REPLICA-HIT buckets=" + replicaHitBuckets.Count.ToString(CultureInfo.InvariantCulture));
    }

    private void WriteReplicaHitEvidence(string status)
    {
        try
        {
            Dictionary<string, object> evidence = new Dictionary<string, object>();
            evidence["schema"] = 1;
            evidence["issue"] = 312;
            evidence["measurement"] = "Motion";
            evidence["parentIssue"] = 23;
            evidence["instanceId"] = ReplicaHitInstanceId;
            evidence["role"] = role;
            evidence["status"] = status;
            evidence["validated"] = replicaHitValidated;
            evidence["passed"] = replicaHitPassed;
            evidence["failure"] = instanceFirstFailure;
            evidence["arenaRequested"] = instanceArenaRequested;
            evidence["arenaIdentityOk"] = instanceArenaIdentityOk;
            evidence["arenaEntrance"] = instanceArenaEntrance;
            evidence["arenaIdentity"] = instanceArenaIdentity;
            evidence["arenaProblem"] = instanceArenaProblem;
            evidence["arenaLayoutHash"] = instanceArenaLayoutHash;
            evidence["arenaRoomIndex"] = instanceArenaRoomIndex;
            evidence["arenaPrototypeIndex"] = instanceArenaPrototypeIndex;
            evidence["fixtureHealth"] = InstanceFixtureHealth;
            evidence["fixtureHealthAdjusted"] = fixtureHealthAdjusted;
            evidence["fixtureHealthRestored"] = fixtureHealthRestored;
            evidence["fixtureHealthPlayers"] = fixtureHealthPlayers.Count;
            evidence["fixtureHealthMaximum"] = InstanceFixtureHealth;
            evidence["fixtureHealthOneshot"] = InstanceFixtureHealthOneShot;
            evidence["fixtureHealthScope"] = "every PlayerController in this process, one native instance window; restored at teardown";
            evidence["collisionAndDamageUnmodified"] = true;
            evidence["nativeEffectsUnmodified"] = true;
            evidence["diagnosticsInstalled"] = replicaHitDiagnosticsInstalled;
            evidence["enemy"] = replicaHitEnemyName;
            evidence["enemyRegistered"] = replicaHitRegisteredText();
            evidence["bullet"] = replicaHitBulletName;
            evidence["bulletPrefab"] = replicaHitBulletPrefabName;
            evidence["bulletHitsPlayers"] = replicaHitBulletHitsPlayers;
            evidence["bulletPrefabSpeed"] = replicaHitBulletPrefabSpeed;
            evidence["bulletDamage"] = replicaHitBulletDamage;
            evidence["clientCenter"] = new float[] { replicaHitClientCenter.x, replicaHitClientCenter.y };
            List<uint> allIds = new List<uint>(replicaHitHostIds);
            for (int i = 0; i < replicaHitRemoteIds.Count; i++)
                if (!allIds.Contains(replicaHitRemoteIds[i])) allIds.Add(replicaHitRemoteIds[i]);
            List<uint> nearIds = new List<uint>();
            List<uint> farIds = new List<uint>();
            for (int i = 0; i < allIds.Count; i++)
            {
                string bucket = ReplicaHitBucketOf(allIds[i]);
                if (bucket == "near") nearIds.Add(allIds[i]);
                else if (bucket == "far") farIds.Add(allIds[i]);
            }
            int nearHits = ReplicaHitBucketHitCount("near");
            int farHits = ReplicaHitBucketHitCount("far");
            int disabledHits = 0, specEnabledHits = 0, inactiveHits = 0;
            for (int i = 0; i < replicaHitEvents.Count; i++)
            {
                ReplicaHitEvent row = replicaHitEvents[i];
                if (!row.replica) continue;
                if (!row.enabled) disabledHits++;
                if (row.specRigidbodyEnabled) specEnabledHits++;
                if (!row.active) inactiveHits++;
            }
            evidence["created"] = replicaHitCreated;
            evidence["hostWorldIds"] = replicaHitHostIds.ToArray();
            evidence["remoteWorldIds"] = replicaHitRemoteIds.ToArray();
            evidence["expectedWorldIds"] = replicaHitExpectedIds.ToArray();
            evidence["fixtureSpeed"] = ReplicaHitSpeed;
            evidence["nearSpawnOffsetX"] = ReplicaHitNearSpawnOffsetX;
            evidence["nearShots"] = ReplicaHitNearShots;
            evidence["nearFrameGap"] = ReplicaHitNearFrameGap;
            evidence["farShots"] = ReplicaHitFarShots;
            evidence["farFrameGap"] = ReplicaHitFarFrameGap;
            evidence["nearCreated"] = replicaHitNearCreated;
            evidence["farCreated"] = replicaHitFarCreated;
            evidence["nearWorldIds"] = nearIds.ToArray();
            evidence["farWorldIds"] = farIds.ToArray();
            evidence["nearHitEvents"] = nearHits;
            evidence["farHitEvents"] = farHits;
            evidence["unknownBucketHitEvents"] = ReplicaHitUnknownBucketHitCount();
            evidence["hitWorldIds"] = ReplicaHitHitWorldIds();
            evidence["hitProjectileDisabledEvents"] = disabledHits;
            evidence["hitSpecRigidbodyEnabledEvents"] = specEnabledHits;
            evidence["hitInactiveEvents"] = inactiveHits;
            evidence["replicaNoProjectileRequested"] =
                Environment.GetEnvironmentVariable("ETGM_REPLICA_NO_PROJECTILE") == "1";
            evidence["replicaNoProjectileEnvRaw"] =
                Environment.GetEnvironmentVariable("ETGM_REPLICA_NO_PROJECTILE") ?? "";
            evidence["allHitEvents"] = replicaHitAllEvents;
            evidence["remoteHitEvents"] = replicaHitRemoteEvents;
            evidence["damageObserved"] = replicaHitDamageObserved;
            evidence["healthBefore"] = replicaHitHealthBefore;
            evidence["healthAfter"] = replicaHitHealthAfter;
            evidence["healthMinimum"] = replicaHitHealthMinimum;
            evidence["windowSeconds"] = replicaHitWindowSeconds;
            evidence["events"] = replicaHitEvents.ToArray();
            evidence["checks"] = instanceChecks.ToArray();
            evidence["boundary"] = "Observation fixture only. The host spawns one real AIActor and uses its real "
                + "AIBulletBank to fire six near-bucket projectiles (same (-1,0) axis, one every 8 frames) and "
                + "three far -3-unit coverage projectiles at the client's fixed local-player center. The far "
                + "bucket is recorded but never judged. The client records Projectile.HandleDamage calls and "
                + "compares the local player's actual HealthHaver before/after the window; a replica is "
                + "identified only by the product's own remoteProjectileIds table. Every hit row also records "
                + "projectile.enabled/specRigidbody.enabled so the ETGM_REPLICA_NO_PROJECTILE=1 arm is proven "
                + "from the same receipt. No src/ file, collision layer, damage value, or authority path is changed.";
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed) throw new InvalidDataException("replica-hit evidence serialization failed: " + result.FormattedMessages);
            File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
                fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
            Log("REPLICA-HIT evidence status=" + status + " role=" + role
                + " created=" + replicaHitCreated.ToString(CultureInfo.InvariantCulture)
                + " hostIds=" + replicaHitHostIds.Count.ToString(CultureInfo.InvariantCulture)
                + " remoteIds=" + replicaHitRemoteIds.Count.ToString(CultureInfo.InvariantCulture)
                + " remoteEvents=" + replicaHitRemoteEvents.ToString(CultureInfo.InvariantCulture)
                + " damage=" + replicaHitDamageObserved
                + " health=" + replicaHitHealthBefore.ToString("F3", CultureInfo.InvariantCulture)
                + "->" + replicaHitHealthAfter.ToString("F3", CultureInfo.InvariantCulture));
        }
        catch (Exception e)
        {
            Log("REPLICA-HIT evidence write FAILED " + e.GetType().Name + ": " + e.Message);
        }
    }

    private string replicaHitRegisteredText()
    {
        return replicaHitEnemyRegistered ? "1" : "0";
    }
}
