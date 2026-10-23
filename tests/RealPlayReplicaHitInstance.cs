// tests/RealPlayReplicaHitInstance.cs
// #312 前置：客机侧“敌方弹丸副本是否打到本地玩家”的可重复观察夹具。
//
// 只做一件事：主机在确定性空场地里生成一个真实 AIActor，用它的真实 AIBulletBank 朝客机
// 本地玩家所在的固定点生成四发真实敌方弹丸（一发近距离对照 + 三发常规距离）；客机侧用 Harmony 只读地记录
// Projectile.HandleDamage 是否以副本身份打到本地 PlayerController，并在窗口结束时比较
// 本地 HealthHaver 的实际血量。判据是“血量真的下降 + 命中对象是产品 remoteProjectileIds
// 里的副本”，不是帧数，也不是弹丸可见。
//
// 边界：
//   * 不改 src/、不改产品伤害/碰撞/权限逻辑，不改正式角色配置；
//   * 只为观察窗口把本进程 PlayerController 的血量一次性提高到 1000（ETGM_FIXTURE_HEALTH
//     + ETGM_FIXTURE_HEALTH_ONESHOT=1，由 wrapper 设置），teardown 恢复；
//   * 只生成自己拥有的一个 AIActor 和四发弹丸，teardown 销毁自己生成的对象；
//   * 主机端也记录，但“客机受击成立”只由 B 端证据判定。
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
    private const float ReplicaHitSpeed = 8f;

    private bool ReplicaHitMode { get { return projectileInstanceId == ReplicaHitInstanceId; } }

    [Serializable]
    private sealed class ReplicaHitEvent
    {
        public int frame;
        public float seconds;
        public uint worldId;
        public bool replica;
        public string projectile, owner;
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
        row.projectile = projectile.name;
        try { row.owner = projectile.Owner == null ? "-" : projectile.Owner.name; }
        catch (Exception) { row.owner = "-"; }
        row.healthBefore = player.healthHaver.GetCurrentHealth();
        row.healthAfter = row.healthBefore;
        replicaHitAllEvents++;
        if (replica) replicaHitRemoteEvents++;
        if (replicaHitEvents.Count < 64) replicaHitEvents.Add(row);
        replicaHitLastEvent = row;
        if (replica)
            Log("REPLICA-HIT event role=" + role + " frame=" + row.frame.ToString(CultureInfo.InvariantCulture)
                + " replica=1 worldId=" + worldId.ToString(CultureInfo.InvariantCulture)
                + " projectile=" + row.projectile + " owner=" + row.owner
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
            }
        }
        catch (Exception) { }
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
            replicaHitClientCenter = player.specRigidbody.UnitCenter;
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
                ReplicaHitFireVolley();
                float idUntil = Time.realtimeSinceStartup + 1f;
                while (replicaHitHostIds.Count == 0 && Time.realtimeSinceStartup < idUntil)
                {
                    ReplicaHitSnapshotHostIds();
                    yield return null;
                }
                ReplicaHitSnapshotHostIds();
                File.WriteAllLines(Path.Combine(root, "A-replica-hit-worldids.tsv"),
                    ReplicaHitHostIdsText(replicaHitHostIds));
                Log("REPLICA-HIT fired created=" + replicaHitCreated.ToString(CultureInfo.InvariantCulture)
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
                InstanceCheck(replicaHitHostIds.Count >= 1, "replica-hit host registered a product world id", "NOT_OBSERVED");
            }
            else
            {
                InstanceCheck(replicaHitRemoteIds.Count >= 1, "replica-hit client received a product remote projectile", "NOT_OBSERVED");
                InstanceCheck(replicaHitRemoteEvents >= 1, "replica projectile hit the local player", "FAIL_NO_REPLICA_HIT");
                InstanceCheck(replicaHitDamageObserved, "local player health actually decreased", "FAIL_NO_PLAYER_DAMAGE");
                InstanceCheck(replicaHitEvents.Count > 0, "replica-hit evidence recorded at least one hit event", "NOT_OBSERVED");
            }
            replicaHitValidated = replicaHitArenaOk && replicaHitDiagnosticsInstalled
                && (role == "A" ? replicaHitEnemy != null : replicaHitPlayer != null);
            replicaHitPassed = instanceFailures == 0;
            if (instanceStatus == null)
                instanceStatus = replicaHitPassed ? "OBSERVED_REVIEW_REQUIRED" : "FAIL_OR_INTERRUPTED";
            WriteReplicaHitEvidence(instanceStatus);
            yield return Barrier("replica-hit-evidence");
            WriteReplicaHitEvidence(instanceStatus);
            Check(instanceFailures == 0, "replica-hit native observation checks "
                + (instanceFirstFailure == null ? string.Empty : instanceFirstFailure));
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

    private void ReplicaHitFireVolley()
    {
        AIBulletBank bank = replicaHitEnemy == null ? null : replicaHitEnemy.bulletBank;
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
        int spawned = 0;
        for (int i = -2; i <= 1; i++)
        {
            try
            {
                // i=-2 is a point-blank control at -1 unit; the other three start at -3 units.
                float spawnOffset = i == -2 ? -1f : ReplicaHitSpawnOffsetX;
                Vector2 spawn = replicaHitClientCenter
                    + new Vector2(spawnOffset, i == -2 ? 0f : i * 0.2f);
                float direction = BraveMathCollege.Atan2Degrees(replicaHitClientCenter - spawn);
                GameObject go = bank.CreateProjectileFromBank(spawn, direction, bulletName, null, true, true, false);
                if (go == null) continue;
                Projectile projectile = go.GetComponent<Projectile>();
                if (projectile == null) continue;
                projectile.SetOwnerSafe(replicaHitEnemy, replicaHitEnemy.GetActorName());
                projectile.Speed = ReplicaHitSpeed;
                projectile.SendInDirection(new Vector2(1f, 0f), false, false);
                replicaHitCreatedProjectiles.Add(projectile);
                spawned++;
                Log("REPLICA-HIT spawn ordinal=" + spawned.ToString(CultureInfo.InvariantCulture)
                    + " at=" + Vec(spawn) + " collidesPlayer=" + projectile.collidesWithPlayer
                    + " speed=" + projectile.Speed.ToString("F3", CultureInfo.InvariantCulture)
                    + " vel=" + Vec(projectile.specRigidbody != null ? projectile.specRigidbody.Velocity : Vector2.zero));
            }
            catch (Exception e)
            {
                Log("REPLICA-HIT spawn-exception " + e.GetType().Name + ": " + e.Message);
            }
        }
        replicaHitCreated = spawned;
        InstanceFatal(spawned >= 1, "NOT_OBSERVED", "replica-hit host spawned a real enemy projectile");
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
            evidence["created"] = replicaHitCreated;
            evidence["hostWorldIds"] = replicaHitHostIds.ToArray();
            evidence["remoteWorldIds"] = replicaHitRemoteIds.ToArray();
            evidence["expectedWorldIds"] = replicaHitExpectedIds.ToArray();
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
                + "AIBulletBank to fire four real enemy projectiles at the client's fixed local-player center. "
                + "The client records Projectile.HandleDamage calls and compares the local player's actual "
                + "HealthHaver before/after the window; a replica is identified only by the product's own "
                + "remoteProjectileIds table. No src/ file, collision layer, damage value, or authority path is changed.";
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
