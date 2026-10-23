// g106: minimal native observation entry for one original BashelliskSideWave1 execution.
// The enemy bank, the AttackBehaviors selector, the script classes and the projectile
// objects are the originals; nothing here re-implements the trajectory or the bank.
// The fixture stops only its own source actor controllers and its own BulletScriptSource.
// Bullet damage, collision and rendering stay untouched.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string InstanceEnemyGuid = "da797878d215453abba824ff902e21b4";
    private const string InstanceScriptType = "BashelliskSideWave1";
    private const float InstanceWallInset = 1f;
    private const float InstanceSafetyMargin = 0.5f;
    // Fixture health, applied to EVERY PlayerController this peer owns so a probe-driven bullet cannot
    // end the run by downing a participant before the evidence window closes. Not a difficulty change:
    // the official character config is untouched, damage / collision / authority logic is untouched, and
    // the value is restored at teardown. Scope: every PlayerController in this process, for the duration
    // of one instance run only. Raised from 100 to 1000 (2026-10-17): 100 was survivable-by-luck rather
    // than by construction on the longer instance windows.
    //
    // Two things this has to get right, both learned from a real run on 2026-10-17:
    //   * "the player" is not `GameManager.PrimaryPlayer` alone. A peer's own character under co-op
    //     ("different characters", role B a real second seat) is a different PlayerController, and if
    //     only PrimaryPlayer is raised that peer's own character keeps its real 3 hearts and still dies.
    //     So the whole `GameManager.AllPlayers` set is walked.
    //   * the game re-applies the real health itself (`PlayerController.HealthChanged` logs
    //     "changing health to: N|N") after a floor/session reset, which overwrites a single change made
    //     once at setup. So the value is re-asserted every observation frame, not only once.
    // The per-player originals are captured before the first change and restored at teardown.
    // 2026-10-19 复核：1000 点血会让 GameUIHeartController.UpdateHealth 按
    // CeilToInt(maxHealth) 生成约 1000 个心形控件（decompiled/GameUIHeartController.cs:342），
    // 每次写血量都付这个代价，是夹具自带的强干扰源。默认值保持不变，
    // 但允许 ETGM_FIXTURE_HEALTH 覆盖，用来做“原始血量 / 20 / 1000”的固定场景对照。
    // fixture-only（#282v）：默认关；=1 时每个玩家只补一次血，ETGM_FIXTURE_HEALTH 的伤害才能真的打空并出现 DOWN。
    private static readonly bool InstanceFixtureHealthOneShot = Environment.GetEnvironmentVariable("ETGM_FIXTURE_HEALTH_ONESHOT") == "1";
    // 最大生命被游戏打回角色原值时再写回夹具上限，并把当前血补到这个上限一次。
    // 上限已经是夹具值时，不再把掉下去的当前血补满。
    private static readonly bool InstanceFixtureHealthNoRefill = Environment.GetEnvironmentVariable("ETGM_FIXTURE_HEALTH_NO_REFILL") == "1";
    private static readonly float InstanceFixtureHealth = FixtureHealthFromEnvironment();
    private static float FixtureHealthFromEnvironment()
    {
        string raw = Environment.GetEnvironmentVariable("ETGM_FIXTURE_HEALTH");
        float parsed;
        if (raw != null && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
            && parsed > 0f)
            return parsed;
        return 1000f;
    }
    // 10x10 px 原版弹体 = 0.625 单位直径 → 半径为 0.3125；扫描按此半径加宽。
    private const float InstanceBulletRadius = 0.3125f;
    private const float InstanceScanStep = 0.5f;
    private const float InstanceMaximumScanDistance = 40f;
    private const int InstanceMaximumDryTicks = 2400;
    private const int InstanceMaximumRows = 60000;

    private string projectileInstanceId;
    private int projectileInstanceIssue;
    // Fixture-health bookkeeping, published in the evidence so a run whose players were never actually
    // raised (or never restored) is visible rather than assumed. Instance fields, not locals: the evidence
    // writer runs in a different method from the setup that raises and restores them. The originals are
    // captured per PlayerController so teardown restores exactly what each one had.
    // fixtureHealthArmed: this launch really wants the fixture-health window (set only by a driver's
    // RequestFixtureHealth). fixtureHealthCaptured: the pre-raise originals have been taken, either from
    // Awake (before any driver setup) or from the first request when the probe started with no player yet.
    private bool fixtureHealthAdjusted, fixtureHealthRestored, fixtureHealthArmed, fixtureHealthCaptured;
    private readonly List<PlayerController> fixtureHealthPlayers = new List<PlayerController>();
    private readonly List<float> fixtureHealthOriginalMaximum = new List<float>();
    private readonly List<float> fixtureHealthOriginalHealth = new List<float>();
    private readonly List<float> fixtureHealthObserved = new List<float>();
    private readonly List<bool> fixtureHealthRaised = new List<bool>();
    private bool ProjectileInstanceMode { get { return !String.IsNullOrEmpty(projectileInstanceId); } }
    private readonly List<Bullet> instanceBullets = new List<Bullet>();
    private readonly List<Projectile> instanceProjectiles = new List<Projectile>();
    private readonly List<uint> instanceWorldIds = new List<uint>();
    private readonly List<Vector2> instanceFlights = new List<Vector2>();
    private readonly List<float> instanceClearances = new List<float>();
    private readonly List<bool> instanceEnded = new List<bool>();
    private readonly List<string> instanceEnds = new List<string>();
    private readonly List<string> instanceEngineEnds = new List<string>();
    private readonly List<int> instanceFirstTick = new List<int>();
    private readonly List<int> instanceLastTick = new List<int>();
    private readonly List<int> instancePreviousTick = new List<int>();
    private readonly List<Vector2> instancePreviousPosition = new List<Vector2>();
    private readonly List<Vector2> instancePreviousRigid = new List<Vector2>();
    private readonly List<Vector2> instancePreviousPredicted = new List<Vector2>();
    private readonly List<int> instanceSpeedSign = new List<int>();
    private readonly List<float> instanceExcursion = new List<float>();
    private readonly List<int> instanceProfileRows = new List<int>();
    private readonly List<int> instanceProfileMismatch = new List<int>();
    private readonly List<int> instanceTeleports = new List<int>();
    // g202 (#36): the two halves of what used to be one "teleport" counter, published per bullet so a
    // reader can tell a product jump from a paused frame without re-deriving it. `stallFrames` counts
    // the samples in which nothing at all moved (the script tick did not advance, the script position
    // did not move and the visible rigidbody did not move); `maximumStep` is the largest single-sample
    // script displacement that was really observed. A real product jump raises `maximumStep` far past
    // the per-tick bound; the engine's own hit pause only raises `stallFrames`.
    private readonly List<int> instanceStallFrames = new List<int>();
    private readonly List<float> instanceMaximumStep = new List<float>();
    private readonly List<int> instanceReverseSegments = new List<int>();
    private readonly List<float> instanceMinimumSpeed = new List<float>();
    private readonly List<float> instanceMaximumSpeed = new List<float>();
    // 生成瞬间保存的只读身份：退出输出绝不从已销毁实体回读。
    private readonly List<string> instancePrefabNames = new List<string>();
    private readonly List<string> instanceOwnerNames = new List<string>();
    private readonly List<string> instanceSpriteNames = new List<string>();
    private readonly List<string> instanceComponentNames = new List<string>();
    private readonly List<float> instanceBaseSpeed = new List<float>();
    private readonly List<float> instanceBaseDamage = new List<float>();
    private readonly List<float> instanceBaseRange = new List<float>();
    private readonly List<float> instanceBaseForce = new List<float>();
    private readonly List<float> instanceInitialSpeed = new List<float>();
    private readonly List<float> instanceInitialDirection = new List<float>();
    private readonly List<int> instanceInitialTick = new List<int>();
    private readonly List<bool> instanceRendererVisible = new List<bool>();
    private float instanceBankTimeScale;
    private long instanceWatchTicks;
    private long instanceObservationStartedTick;
    private readonly List<string> instanceFrameRows = new List<string>();
    private readonly List<string> instanceEventRows = new List<string>();
    private readonly List<uint> instanceReplicaOrder = new List<uint>();
    private readonly HashSet<uint> instanceReplicaRemoved = new HashSet<uint>();
    private readonly Dictionary<uint, int> instanceReplicaFirstFrame = new Dictionary<uint, int>();
    private readonly Dictionary<uint, int> instanceReplicaLastFrame = new Dictionary<uint, int>();
    private readonly Dictionary<uint, int> instanceReplicaRows = new Dictionary<uint, int>();
    private readonly Dictionary<uint, int> instanceReplicaReversals = new Dictionary<uint, int>();
    private readonly Dictionary<uint, float> instanceReplicaMinimumAxis = new Dictionary<uint, float>();
    private readonly Dictionary<uint, float> instanceReplicaMaximumAxis = new Dictionary<uint, float>();
    private readonly Dictionary<uint, float> instanceReplicaPreviousAxis = new Dictionary<uint, float>();
    private readonly Dictionary<uint, int> instanceReplicaDirection = new Dictionary<uint, int>();
    private readonly Dictionary<uint, Vector2> instanceReplicaLastPosition = new Dictionary<uint, Vector2>();
    private readonly List<Projectile> instanceReplicaScratch = new List<Projectile>();
    private readonly List<Vector2> instanceReplicaPositions = new List<Vector2>();
    private readonly List<ProjectileInstanceCheck> instanceChecks = new List<ProjectileInstanceCheck>();
    private GameObject instanceSourceObject;
    private BulletScriptSource instanceSource;
    private AIActor instanceActor;
    private float[] instanceDrySpeeds;
    private string[] instanceDryPhases;
    private float[] instanceDryDirections;
    private float[] instanceDryInitialSpeeds;
    private int instanceDryTicks, instanceDryReverseSegments;
    private string instanceDryPhaseSpans;
    private float instanceDryExcursion, instanceDryMaximumSpeed;
    private string instanceSelectorName, instanceSelectorSource;
    private int instanceAttackBehaviors;
    private string instanceRoomName, instanceActorName, instanceBankName;
    private int instanceActorNetworkId;
    private bool instanceRootEndedImmediately, instanceCaptureArmed, instanceArenaValidated;
    // g138 fixture arena identity (only meaningful when the launch requested the arena): the
    // generated room must be this fixture's own prototype and the floor's entrance, and both peers
    // must report the same prototype identity and layout index.
    private string projectileArenaArgument, instanceArenaIdentity, instanceArenaProblem, instanceArenaLayoutHash;
    private bool instanceArenaRequested, instanceArenaIdentityOk, instanceArenaEntrance;
    private int instanceArenaRoomIndex = -1, instanceArenaPrototypeIndex = -1;
    private int instanceArenaOpenCells, instanceArenaTotalCells;
    private int instancePhase, instanceRows, instanceDrops, instanceFailures;
    private int instanceLaneCandidate = -1, instanceLaneCandidates, instanceLaneScans;
    private IDictionary<int, SpeculativeRigidbody> instanceClearanceTargets;
    private string instanceStatus, instanceFirstFailure;
    private float instanceStarted;
    private Vector2 instanceFirePoint, instanceAxis, instancePerpendicular;
    private float instancePositiveClearance, instanceNegativeClearance, instanceRequiredClearance;
    private float instanceObserverClearance;

    private void InstallProjectileInstanceDiagnostics(Harmony observation)
    {
        if (!ProjectileInstanceMode) return;
        InstallBulletKingDiagnostics(observation);
        InstallCrazySpinDiagnostics(observation);
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet",
                new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstanceBulletVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
                new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstanceBulletTermination"));
        if (ReplicaHitMode) InstallReplicaHitDiagnostics(observation);
    }

    // The real original Vanish() path: Bullet.Vanish -> BulletManager.DestroyBullet.
    public static void InstanceBulletVanish(Bullet deadBullet)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.ProjectileInstanceMode) return;
        probe.RecordInstanceTermination(deadBullet, "script_vanish", null);
    }

    // The real native termination path. DieInAir without a preceding script Vanish means
    // the engine ended the bullet; HitRigidbody/HitTile mean a real collision.
    public static void InstanceBulletTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.ProjectileInstanceMode || __instance == null) return;
        probe.RecordInstanceTermination(__instance.bullet, "native_termination", destroyType.ToString());
    }

    private void RecordInstanceTermination(Bullet bullet, string kind, string detail)
    {
        if (CrazySpinMode) { RecordCrazySpinTermination(bullet, kind, detail); return; }
        if (BulletKingMode) { RecordBulletKingTermination(bullet, kind, detail); return; }
        long eventTick = Stopwatch.GetTimestamp();
        if (bullet == null) return;
        int index = -1;
        for (int i = 0; i < instanceBullets.Count; i++)
            if (ReferenceEquals(instanceBullets[i], bullet)) { index = i; break; }
        if (index < 0) return;
        string text = detail == null ? kind : kind + ":" + detail;
        if (instanceEngineEnds[index].Contains(text)) return;
        instanceEngineEnds[index] = instanceEngineEnds[index].Length == 0 ? text : instanceEngineEnds[index] + "," + text;
        if (kind == "script_vanish") instanceEnds[index] = "script_vanish";
        else if (instanceEnds[index].Length == 0) instanceEnds[index] = text;
        if (instanceEnded[index]) return;
        instanceEnded[index] = true;
        // g197 (#33): the pressure entry's own simultaneous-alive counter, advanced by the real
        // termination event and never by the schedule.
        if (BashelliskPressureMode && pressureLive > 0) pressureLive--;
        RecordInstanceEvent(index, kind, detail, eventTick);
        if (instanceStatus != null) return;
        // g201 (#36): the red shotgun entry's own end-path judgement accepts a real collision as an
        // end event ("every end is a real script Vanish or a real collision",
        // RealPlayRedShotgunInstance.cs). The shared classifier below contradicts it: it stamps the
        // run FAIL_ARENA on the first HitRigidbody/HitTile, which is how a run whose every real check
        // passed still published status=FAIL_ARENA. For this entry the end path is judged in one
        // place only -- its own check -- so the shared label must not override it. Any other native
        // termination stays a loud NOT_OBSERVED.
        if (RedShotgunMode)
        {
            if (kind != "script_vanish" && detail != "DieInAir"
                && detail != "HitRigidbody" && detail != "HitTile") instanceStatus = "NOT_OBSERVED";
            return;
        }
        if (kind != "script_vanish" && (detail == "HitRigidbody" || detail == "HitTile")) instanceStatus = "FAIL_ARENA";
        else if (kind != "script_vanish" && detail != "DieInAir") instanceStatus = "NOT_OBSERVED";
    }

    private void RecordInstanceEvent(int index, string kind, string detail, long eventTick)
    {
        if (instanceEventRows.Count >= InstanceMaximumRows) { instanceDrops++; return; }
        Bullet bullet = instanceBullets[index];
        Projectile projectile = index < instanceProjectiles.Count ? instanceProjectiles[index] : null;
        Vector2 position = bullet == null ? Vector2.zero : bullet.Position;
        float axis = bullet == null ? 0f : Vector2.Dot(position - instanceFirePoint, instanceAxis);
        instanceEventRows.Add(role + "\tnative\t" + Time.frameCount + "\t"
            + (Time.realtimeSinceStartup - instanceStarted).ToString("F4", CultureInfo.InvariantCulture)
            + "\t" + kind + "\t" + index + "\t"
            + (index < instanceWorldIds.Count ? instanceWorldIds[index].ToString(CultureInfo.InvariantCulture) : "-")
            + "\t" + (bullet == null ? "-" : bullet.Tick.ToString(CultureInfo.InvariantCulture))
            + "\t" + (bullet == null ? "-" : bullet.Speed.ToString("F5", CultureInfo.InvariantCulture))
            + "\t" + (bullet == null ? "-" : bullet.Direction.ToString("F5", CultureInfo.InvariantCulture))
            + "\t" + axis.ToString("F5", CultureInfo.InvariantCulture)
            + "\t" + position.x.ToString("F5", CultureInfo.InvariantCulture)
            + "\t" + position.y.ToString("F5", CultureInfo.InvariantCulture)
            + "\t" + (projectile == null ? "-" : projectile.specRigidbody.UnitCenter.x.ToString("F5", CultureInfo.InvariantCulture))
            + "\t" + (projectile == null ? "-" : projectile.specRigidbody.UnitCenter.y.ToString("F5", CultureInfo.InvariantCulture))
            + "\t" + (detail == null ? "-" : detail)
            + "\t" + eventTick.ToString(CultureInfo.InvariantCulture));
    }

    private void RecordInstanceReplicaEvent(uint id, string kind, Vector2 position)
    {
        long eventTick = Stopwatch.GetTimestamp();
        if (instanceEventRows.Count >= InstanceMaximumRows) { instanceDrops++; return; }
        float axis = Vector2.Dot(position - instanceFirePoint, instanceAxis);
        instanceEventRows.Add(role + "\treplica\t" + Time.frameCount + "\t"
            + (Time.realtimeSinceStartup - instanceStarted).ToString("F4", CultureInfo.InvariantCulture)
            + "\t" + kind + "\t-\t" + id.ToString(CultureInfo.InvariantCulture)
            + "\t-\t-\t-\t" + axis.ToString("F5", CultureInfo.InvariantCulture)
            + "\t" + position.x.ToString("F5", CultureInfo.InvariantCulture)
            + "\t" + position.y.ToString("F5", CultureInfo.InvariantCulture)
            + "\t" + position.x.ToString("F5", CultureInfo.InvariantCulture)
            + "\t" + position.y.ToString("F5", CultureInfo.InvariantCulture)
            + "\t" + instanceReplicaRows.Count.ToString(CultureInfo.InvariantCulture)
            + "\t" + eventTick.ToString(CultureInfo.InvariantCulture));
    }

    private void OnInstanceBulletSpawned(Bullet bullet, Projectile projectile)
    {
        long eventTick = Stopwatch.GetTimestamp();
        if (!instanceCaptureArmed || bullet == null || projectile == null) return;
        instanceBullets.Add(bullet);
        instanceProjectiles.Add(projectile);
        instanceWorldIds.Add(0u);
        float radians = bullet.Direction * Mathf.Deg2Rad;
        Vector2 flight = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
        instanceFlights.Add(flight);
        instanceClearances.Add(0f);
        instanceEnded.Add(false);
        instanceEnds.Add(string.Empty);
        instanceEngineEnds.Add(string.Empty);
        instanceFirstTick.Add(-1);
        instanceLastTick.Add(-1);
        instancePreviousTick.Add(-1);
        instancePreviousPosition.Add(Vector2.zero);
        instancePreviousRigid.Add(Vector2.zero);
        instancePreviousPredicted.Add(Vector2.zero);
        instanceSpeedSign.Add(bullet.Speed < 0f ? -1 : 1);
        instanceExcursion.Add(0f);
        instanceProfileRows.Add(0);
        instanceProfileMismatch.Add(0);
        instanceTeleports.Add(0);
        instanceStallFrames.Add(0);
        instanceMaximumStep.Add(0f);
        instanceReverseSegments.Add(0);
        instanceMinimumSpeed.Add(float.MaxValue);
        instanceMaximumSpeed.Add(float.MinValue);
        // 立即保存只读身份与初速方向：Projectile 之后会被销毁，退出输出不能回读。
        instanceInitialSpeed.Add(bullet.Speed);
        instanceInitialDirection.Add(bullet.Direction);
        instanceInitialTick.Add(bullet.Tick);
        if (BashelliskPressureMode)
        {
            // g197 (#33): the pressure entry's own load bookkeeping. Which volley created this
            // bullet, how many are alive right now and the most that ever were; nothing else is
            // added to the spawn path, so the performance measurement writes no per-bullet resource.
            pressureVolleyOfBullet.Add(pressureDispatchOrdinal);
            pressureLive++;
            if (pressureLive > pressurePeak) pressurePeak = pressureLive;
        }
        string components = null;
        try
        {
            instanceBankTimeScale = instanceActor != null && instanceActor.bulletBank != null
                ? instanceActor.bulletBank.TimeScale : 0f;
            // The per-bullet resource identity is written for every entry except the pressure
            // entry's performance measurement, which records the real IDs, initial state and end
            // of every bullet but no prefab/owner/sprite/component/base-data snapshot.
            if (InstanceWritesBulletDetail)
            {
                instancePrefabNames.Add(projectile.name);
                instanceOwnerNames.Add(projectile.Owner == null ? null : projectile.Owner.name);
                instanceSpriteNames.Add(projectile.sprite == null ? null : projectile.sprite.name);
                instanceBaseSpeed.Add(projectile.baseData.speed);
                instanceBaseDamage.Add(projectile.baseData.damage);
                instanceBaseRange.Add(projectile.baseData.range);
                instanceBaseForce.Add(projectile.baseData.force);
                Component[] attached = projectile.GetComponents<Component>();
                StringBuilder names = new StringBuilder();
                for (int c = 0; c < attached.Length && c < 12; c++)
                {
                    if (attached[c] == null) continue;
                    if (names.Length > 0) names.Append(';');
                    names.Append(attached[c].GetType().Name);
                }
                components = names.ToString();
            }
            instanceRendererVisible.Add(projectile.sprite != null && projectile.sprite.renderer != null
                && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy);
        }
        catch (Exception identityError)
        {
            instanceDrops++;
            Log("PROJECTILE-INSTANCE identity-error " + identityError.Message);
        }
        if (instancePrefabNames.Count < instanceBullets.Count) instancePrefabNames.Add(null);
        if (instanceOwnerNames.Count < instanceBullets.Count) instanceOwnerNames.Add(null);
        if (instanceSpriteNames.Count < instanceBullets.Count) instanceSpriteNames.Add(null);
        if (instanceBaseSpeed.Count < instanceBullets.Count) instanceBaseSpeed.Add(0f);
        if (instanceBaseDamage.Count < instanceBullets.Count) instanceBaseDamage.Add(0f);
        if (instanceBaseRange.Count < instanceBullets.Count) instanceBaseRange.Add(0f);
        if (instanceBaseForce.Count < instanceBullets.Count) instanceBaseForce.Add(0f);
        if (instanceRendererVisible.Count < instanceBullets.Count) instanceRendererVisible.Add(false);
        instanceComponentNames.Add(components);
        int index = instanceBullets.Count - 1;
        RecordInstanceEvent(index, "native_spawn", null, eventTick);
        InstanceObserveBulletTick(index, bullet, bullet.Tick, bullet.Position,
            projectile.specRigidbody != null, projectile.specRigidbody == null ? Vector2.zero : projectile.specRigidbody.UnitCenter);
    }

    // 原生净空扫描：房间边界只是外包围，实际净空沿候选方向按弹体半径做有界采样，
    // 命中原生 Tile（墙/坑）或真实物理障碍即截断；不改变任何碰撞设置，也不做随机重试。
    private static float InstanceBoundsClearance(RoomHandler room, Vector2 origin, Vector2 direction)
    {
        if (direction.sqrMagnitude < 0.000001f) return 0f;
        Vector2 lane = direction.normalized;
        Vector2 minimum = room.area.UnitBottomLeft + new Vector2(InstanceWallInset, InstanceWallInset);
        Vector2 maximum = room.area.UnitTopRight - new Vector2(InstanceWallInset, InstanceWallInset);
        float distance = float.MaxValue;
        if (lane.x > 0.0001f) distance = Mathf.Min(distance, (maximum.x - origin.x) / lane.x);
        if (lane.x < -0.0001f) distance = Mathf.Min(distance, (minimum.x - origin.x) / lane.x);
        if (lane.y > 0.0001f) distance = Mathf.Min(distance, (maximum.y - origin.y) / lane.y);
        if (lane.y < -0.0001f) distance = Mathf.Min(distance, (minimum.y - origin.y) / lane.y);
        return Mathf.Clamp(distance, 0f, InstanceMaximumScanDistance);
    }

    private static float InstanceClearance(RoomHandler room, Vector2 origin, Vector2 direction, bool reportBlocker = true)
    {
        Vector2 lane = direction.normalized;
        float distance = InstanceBoundsClearance(room, origin, lane);
        float limit = distance;
        for (float step = 0f; step <= distance; step += InstanceScanStep)
        {
            Vector2 point = origin + lane * step;
            if (InstanceCellBlocked(point) || InstanceObstacleBlocked(point, lane, reportBlocker))
            {
                limit = step;
                break;
            }
        }
        return Mathf.Max(0f, limit);
    }

    // 固定网格和角度顺序；只选择实际净空，不移动障碍或放宽原版行程要求。
    private bool SelectInstanceLane(RoomHandler room)
    {
        Vector2 center = room.area.UnitCenter;
        float diagonal = Mathf.Atan2(room.area.dimensions.y, room.area.dimensions.x);
        float best = -1f;
        instanceClearanceTargets = Field<IDictionary<int, SpeculativeRigidbody>>("remoteTargetBodies");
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
                        int candidate = instanceLaneCandidates++;
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (InstanceBoundsClearance(room, origin, axis) < instanceRequiredClearance
                            || InstanceBoundsClearance(room, origin, -axis) < instanceRequiredClearance
                            || InstanceCellBlocked(origin)) continue;
                        instanceLaneScans++;
                        float positive = InstanceClearance(room, origin, axis, false);
                        float negative = InstanceClearance(room, origin, -axis, false);
                        float minimum = Mathf.Min(positive, negative);
                        float observerClearance = 0f;
                        if (minimum >= instanceRequiredClearance)
                        {
                            Vector2 perpendicular = new Vector2(-axis.y, axis.x);
                            observerClearance = Mathf.Min(InstanceClearance(room, origin, perpendicular, false),
                                InstanceClearance(room, origin, -perpendicular, false));
                        }
                        bool accepted = minimum >= instanceRequiredClearance && observerClearance >= 2f;
                        if (minimum > best || accepted)
                        {
                            best = minimum;
                            instanceFirePoint = origin;
                            instanceAxis = axis;
                            instancePositiveClearance = positive;
                            instanceNegativeClearance = negative;
                            instanceObserverClearance = observerClearance;
                            instanceLaneCandidate = candidate;
                        }
                        if (accepted) return true;
                    }
                }
            }
        }
        return false;
    }

    // 弹体半径覆盖的 3x3 单元采样：墙与坑都算阻挡。
    private static bool InstanceCellBlocked(Vector2 point)
    {
        Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
        DungeonData data = dungeon == null ? null : dungeon.data;
        if (data == null) return true;
        for (int sx = -1; sx <= 1; sx++)
        {
            for (int sy = -1; sy <= 1; sy++)
            {
                Vector2 probe = point + new Vector2(sx * InstanceBulletRadius, sy * InstanceBulletRadius);
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(probe.x), Mathf.FloorToInt(probe.y));
                if (!data.CheckInBoundsAndValid(cell)) return true;
                CellData value = data[cell];
                if (value == null) return true;
                if (value.type == CellType.WALL || value.type == CellType.PIT) return true;
            }
        }
        return false;
    }

    // 真实物理障碍（桌/桶/门等）：只排除动态角色与触发体，不修改任何碰撞层设置。
    private static bool InstanceObstacleBlocked(Vector2 point, Vector2 lane, bool reportBlocker)
    {
        if (PhysicsEngine.Instance == null) return true;
        Vector2 across = new Vector2(-lane.y, lane.x);
        // 按原生像素宽度覆盖整个弹体截面，前后各加半径；这是保守净空，不改弹体碰撞。
        for (float offset = -InstanceBulletRadius; offset <= InstanceBulletRadius; offset += PhysicsEngine.Instance.PixelUnitWidth)
        {
            RaycastResult hit = null;
            try
            {
                if (PhysicsEngine.Instance.Raycast(point + across * offset - lane * InstanceBulletRadius,
                    lane, InstanceScanStep + 2f * InstanceBulletRadius, out hit, true, true,
                    int.MaxValue, CollisionLayer.Projectile, false, InstanceExcludeDynamicBody, null))
                {
                    if (reportBlocker && instance != null) instance.Log("PROJECTILE-INSTANCE lane-blocked point=" + instance.Vec(point)
                        + " object=" + (hit == null || hit.SpeculativeRigidbody == null ? "tile" : hit.SpeculativeRigidbody.name)
                        + " layer=" + (hit == null || hit.OtherPixelCollider == null ? "unknown" : hit.OtherPixelCollider.CollisionLayer.ToString()));
                    return true;
                }
            }
            finally
            {
                if (hit != null) RaycastResult.Pool.Free(ref hit);
            }
        }
        return false;
    }

    private static bool InstanceExcludeDynamicBody(SpeculativeRigidbody body)
    {
        if (body == null || body.GetComponentInParent<PlayerController>() != null
            || body.GetComponentInParent<AIActor>() != null || body.GetComponentInParent<Projectile>() != null) return true;
        // 只按产品实际登记身份排除玩家目标代理，不凭名称或关闭碰撞。
        if (instance != null && instance.instanceClearanceTargets != null)
            foreach (SpeculativeRigidbody target in instance.instanceClearanceTargets.Values)
                if (target == body) return true;
        return false;
    }

    // The selector is taken from the original AttackBehaviors configuration: it must be
    // the unique configured instance and it must resolve to the original script type.
    private static bool FindInstanceSelector(AIActor actor, out BulletScriptSelector selector,
        out string source, out int behaviors)
    {
        selector = null;
        source = null;
        behaviors = 0;
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null) return false;
        List<AttackBehaviorBase> list = actor.behaviorSpeculator.AttackBehaviors;
        for (int i = 0; i < list.Count; i++)
        {
            AttackBehaviorGroup group = list[i] as AttackBehaviorGroup;
            if (group == null || group.AttackBehaviors == null) continue;
            for (int j = 0; j < group.AttackBehaviors.Count; j++)
            {
                AttackBehaviorGroup.AttackGroupItem item = group.AttackBehaviors[j];
                BashelliskShootBehavior behavior = item == null ? null : item.Behavior as BashelliskShootBehavior;
                BulletScriptSelector candidate = behavior == null ? null : behavior.BulletScript;
                if (candidate == null || candidate.IsNull) continue;
                Script resolved = candidate.CreateInstance() as Script;
                Type type = resolved == null ? null : resolved.GetType();
                if (type == null || type.Name != InstanceScriptType) continue;
                behaviors++;
                selector = candidate;
                source = "AttackBehaviors[" + i + "].AttackBehaviors[" + j + "].Behavior.BulletScript";
            }
        }
        return behaviors == 1;
    }

    // Non-spawning sandbox manager: the original Script/WaveBullet code runs unchanged
    // but nothing is created in the world.
    private sealed class InstanceDryManager : IBulletManager
    {
        public readonly List<Bullet> Spawned = new List<Bullet>();
        public float TimeScale { get; set; }
        public Vector2 PlayerPosition() { return Vector2.zero; }
        public Vector2 PlayerVelocity() { return Vector2.zero; }
        public void BulletSpawnedHandler(Bullet bullet) { bullet.Initialize(); Spawned.Add(bullet); }
        public void RemoveBullet(Bullet bullet) { }
        public void DestroyBullet(Bullet deadBullet, bool suppressInAirEffects) { }
        public Vector2 TransformOffset(Vector2 parentPos, string transform) { return parentPos; }
        public float GetTransformRotation(string transform) { return 0f; }
        public Animation GetUnityAnimation() { return null; }
    }

    // Runs the configured original script instance in this build with a non-spawning
    // manager. The required arena distance and the per-tick profile come from the
    // original code, so they are measured instead of assumed.
    private bool DryRunInstanceScript(BulletScriptSelector selector, out string failure)
    {
        failure = null;
        Script script = selector.CreateInstance() as Script;
        if (script == null) { failure = "selector did not create the original script class"; return false; }
        InstanceDryManager manager = new InstanceDryManager();
        manager.TimeScale = 1f;
        script.BulletManager = manager;
        script.Position = Vector2.zero;
        script.Direction = 0f;
        script.Initialize();
        if (manager.Spawned.Count != 2) { failure = "original script fired " + manager.Spawned.Count + " bullets"; return false; }
        for (int i = 0; i < manager.Spawned.Count; i++)
            if (manager.Spawned[i] == null || manager.Spawned[i].GetType().DeclaringType == null
                || manager.Spawned[i].GetType().DeclaringType.Name != InstanceScriptType)
            { failure = "script bullet is not the original nested type"; return false; }
        List<float> speeds = new List<float>();
        List<string> phases = new List<string>();
        List<Bullet> live = new List<Bullet>(manager.Spawned);
        instanceDryDirections = new float[live.Count];
        instanceDryInitialSpeeds = new float[live.Count];
        for (int i = 0; i < live.Count; i++)
        {
            if (live[i].Tick != 0) { failure = "original initial tick was not zero"; return false; }
            instanceDryDirections[i] = live[i].Direction;
            instanceDryInitialSpeeds[i] = live[i].Speed;
        }
        speeds.Add(live[0].Speed);
        phases.Add("spawn0");
        bool[] vanished = new bool[live.Count];
        float excursion = 0f, maximumSpeed = Mathf.Abs(live[0].Speed);
        int reverseSegments = 0, previousSign = live[0].Speed < 0f ? -1 : 1;
        for (int tick = 1; tick <= InstanceMaximumDryTicks; tick++)
        {
            bool any = false;
            float sample = 0f;
            int sampleSign = previousSign;
            for (int i = 0; i < live.Count; i++)
            {
                if (vanished[i]) continue;
                any = true;
                live[i].DoTick();
                excursion = Mathf.Max(excursion, live[i].Position.magnitude);
                if (i == 0 || sample == 0f) { sample = live[i].Speed; sampleSign = live[i].Speed < 0f ? -1 : 1; }
                if (live[i].Destroyed) vanished[i] = true;
            }
            if (!any) break;
            maximumSpeed = Mathf.Max(maximumSpeed, Mathf.Abs(sample));
            if (sampleSign < 0 && previousSign >= 0) reverseSegments++;
            previousSign = sampleSign;
            speeds.Add(sample);
            phases.Add(sampleSign < 0 ? "reverse" + reverseSegments : "forward" + reverseSegments);
        }
        bool finished = true;
        for (int i = 0; i < vanished.Length; i++) if (!vanished[i]) finished = false;
        if (!finished) { failure = "original script did not finish within " + InstanceMaximumDryTicks + " ticks"; return false; }
        instanceDrySpeeds = speeds.ToArray();
        instanceDryPhases = phases.ToArray();
        instanceDryTicks = speeds.Count - 1;
        instanceDryReverseSegments = reverseSegments;
        instanceDryExcursion = excursion;
        instanceDryMaximumSpeed = maximumSpeed;
        StringBuilder spans = new StringBuilder();
        for (int i = 0; i < phases.Count; i++)
        {
            if (i > 0 && phases[i] != phases[i - 1])
                spans.Append(';').Append(phases[i - 1]).Append(':').Append(i);
        }
        spans.Append(';').Append(phases[phases.Count - 1]).Append(':').Append(phases.Count);
        instanceDryPhaseSpans = spans.ToString().TrimStart(';');
        return true;
    }

    // Tick=0 也有真实 dry 初态，和后续每个 DoTick 的结果使用同一索引。
    private string InstancePhaseLabel(int tick)
    {
        if (instanceDryPhases == null || tick < 0 || tick >= instanceDryPhases.Length) return "post";
        return instanceDryPhases[tick];
    }

    private void InstanceCheck(bool passed, string name, string status)
    {
        ProjectileInstanceCheck row = new ProjectileInstanceCheck();
        row.name = name;
        row.passed = passed;
        row.status = passed ? null : status;
        instanceChecks.Add(row);
        if (passed) return;
        instanceFailures++;
        if (instanceFirstFailure == null) instanceFirstFailure = name;
        if (instanceStatus == null || instanceStatus == "OBSERVED_REVIEW_REQUIRED") instanceStatus = status;
        Log("INSTANCE-CHECK false " + status + " " + name);
    }

    private void InstanceFatal(bool ok, string status, string message)
    {
        if (ok) return;
        InstanceCheck(false, message, status);
        Check(false, message);
    }

    private IEnumerator ProjectileInstanceChecks()
    {
        if (CrazySpinMode)
        {
            yield return StartCoroutine(CrazySpinChecks());
            yield break;
        }
        if (BulletKingMode)
        {
            yield return BulletKingInstanceChecks();
            yield break;
        }
        // g197 (#33): the repeated-volley pressure entry is the same admitted instance under the
        // script-overlap wave mode, and it is dispatched first for the same reason the red shotgun
        // entry is: it owns its own setup/finally, and the single-wave body below stays exactly as
        // it was.
        if (BashelliskPressureMode)
        {
            yield return BashelliskPressureInstanceChecks();
            yield break;
        }
        if (RedShotgunMode)
        {
            yield return RedShotgunInstanceChecks();
            yield break;
        }
        PlayerController player = null;
        try
        {
            int issue = int.Parse(Arg("-etgm-projectile-issue"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            projectileInstanceIssue = issue;
            player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            InstanceFatal(player != null && player.healthHaver != null && player.CurrentRoom != null
                && player.CurrentRoom.area != null, "NOT_OBSERVED", "projectile instance has a native current room");
            RoomHandler room = player.CurrentRoom;
            instanceRoomName = room.GetRoomName();
            if (ProjectileInstanceArena.Enabled)
            {
                // g138: the measurement room must be exactly the fixture arena the native generator
                // was told to build, and it must be the floor's entrance (the party's normal
                // generated start position). A mismatch is FAIL_ARENA: this entry never falls back
                // to scanning a natural room for a lane.
                instanceArenaRequested = true;
                string arenaProblem;
                instanceArenaIdentityOk = ProjectileInstanceArena.Validate(room, out arenaProblem,
                    out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
                instanceArenaProblem = arenaProblem;
                instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
                ProjectileInstanceArena.CountGeneratedCells(room, out instanceArenaOpenCells, out instanceArenaTotalCells);
                instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
                instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
                Log("PROJECTILE-INSTANCE-ARENA room=" + instanceRoomName + " " + instanceArenaIdentity
                    + " roomIndex=" + instanceArenaRoomIndex.ToString(CultureInfo.InvariantCulture)
                    + " prototypeIndex=" + instanceArenaPrototypeIndex.ToString(CultureInfo.InvariantCulture)
                    + " entrance=" + (instanceArenaEntrance ? 1 : 0)
                    + " openCells=" + instanceArenaOpenCells.ToString(CultureInfo.InvariantCulture)
                    + "/" + instanceArenaTotalCells.ToString(CultureInfo.InvariantCulture)
                    + " layout=" + instanceArenaLayoutHash
                    + " identity=" + (instanceArenaIdentityOk ? 1 : 0)
                    + (instanceArenaIdentityOk ? "" : " problem=" + instanceArenaProblem));
                InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                    "projectile instance runs in the generated fixture arena: " + (instanceArenaProblem ?? "identity verified"));
                InstanceFatal(instanceArenaEntrance, "FAIL_ARENA",
                    "projectile instance arena is the generated entrance room (normal generation start position) room="
                    + instanceRoomName);
            }
            InstanceFatal(!player.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "projectile instance keeps normal damage authority");
            Vector2 center = room.area.UnitCenter;
            instanceAxis = new Vector2(room.area.dimensions.x, room.area.dimensions.y).normalized;
            instancePerpendicular = new Vector2(-instanceAxis.y, instanceAxis.x);
            instanceFirePoint = center;
            RequestFixtureHealth();
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(InstanceEnemyGuid);
            InstanceFatal(prefab != null, "NOT_OBSERVED", "projectile instance original enemy GUID resolves");
            BulletScriptSelector selector = null;
            string selectorSource = null;
            int attackBehaviors = 0;
            string failure = null;
            bool found = false, dry = false;
            try
            {
                found = FindInstanceSelector(prefab, out selector, out selectorSource, out attackBehaviors);
                instanceSelectorName = found ? selector.scriptTypeName : null;
                instanceSelectorSource = selectorSource;
                instanceAttackBehaviors = attackBehaviors;
                if (found) dry = DryRunInstanceScript(selector, out failure);
            }
            catch (Exception setupError)
            {
                failure = setupError.ToString();
            }
            InstanceFatal(found && dry, "NOT_OBSERVED", "original " + InstanceScriptType
                + " selector/dry run unavailable: " + (failure ?? "missing or ambiguous selector"));
            instanceRequiredClearance = instanceDryExcursion + InstanceSafetyMargin;
            instanceArenaValidated = SelectInstanceLane(room);
            instancePerpendicular = new Vector2(-instanceAxis.y, instanceAxis.x);
            float perpendicularClearance = instanceObserverClearance;
            float playerOffset = Mathf.Clamp(perpendicularClearance * 0.5f, 1.5f, 5f);
            Vector2 observer = instanceFirePoint + instancePerpendicular * (role == "A" ? playerOffset : -playerOffset);
            Log("PROJECTILE-INSTANCE arena room=" + instanceRoomName
                + " dimensions=" + room.area.dimensions.x + "x" + room.area.dimensions.y
                + " origin=" + Vec(instanceFirePoint) + " candidate=" + instanceLaneCandidate
                + " candidates=" + instanceLaneCandidates + " scans=" + instanceLaneScans
                + " axis=" + Vec(instanceAxis)
                + " positive=" + instancePositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + instanceNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + instanceRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " dryTicks=" + instanceDryTicks + " dryReverse=" + instanceDryReverseSegments
                + " selector=" + instanceSelectorName + " source=" + instanceSelectorSource
                + " behaviors=" + instanceAttackBehaviors
                + " observerOffset=" + playerOffset.ToString("F3", CultureInfo.InvariantCulture));
            InstanceFatal(instanceArenaValidated && perpendicularClearance >= 2f, "FAIL_ARENA",
                "projectile instance fixed lane search has sufficient flight and observer clearance");
            InstanceApplyFixtureHealth();
            player.WarpToPoint(observer, false, true);
            if (role == "A")
            {
                // 首 yield 前必须停掉源端无关调度：HeadController 的 Start 会长身体并注册物理回调，
                // Update 会生成拾取实体；behaviorSpeculator/aiShooter 会调度其它攻击。
                try
                {
                    instanceActor = AIActor.Spawn(prefab, instanceFirePoint - instanceAxis * 1.5f, room, false,
                        AIActor.AwakenAnimationType.Default, false);
                }
                catch (Exception spawnError)
                {
                    // The original spawn path can throw for a boss prefab; a missing bank must
                    // never be papered over with a copied bank or a synthetic actor.
                    instanceStatus = "NOT_OBSERVED";
                    Log("PROJECTILE-INSTANCE spawn-error " + spawnError);
                }
                InstanceFatal(instanceActor != null, "NOT_OBSERVED", "projectile instance native bank actor spawned");
                BashelliskHeadController head = instanceActor.GetComponent<BashelliskHeadController>();
                InstanceFatal(head != null && instanceActor.bulletBank != null, "NOT_OBSERVED",
                    "projectile instance native head and bullet bank");
                head.enabled = false;
                if (instanceActor.behaviorSpeculator != null) instanceActor.behaviorSpeculator.enabled = false;
                if (instanceActor.aiShooter != null) instanceActor.aiShooter.enabled = false;
                BashelliskIntroDoer intro = instanceActor.GetComponent<BashelliskIntroDoer>();
                if (intro != null) intro.enabled = false;
                GenericIntroDoer generic = instanceActor.GetComponent<GenericIntroDoer>();
                if (generic != null) generic.enabled = false;
                instanceActor.State = AIActor.ActorState.Normal;
                instanceActor.IsGone = false;
                instanceActorName = instanceActor.name;
                instanceBankName = instanceActor.bulletBank.name;
                Log("PROJECTILE-INSTANCE source prefab=" + instanceActorName + " bank=" + instanceBankName
                    + " guid=" + instanceActor.EnemyGuid + " head=" + head.name
                    + " disabled=head,behaviorSpeculator,aiShooter,intro");
            }
            if (role == "A")
            {
                WriteProjectileInstanceEvidence(null);
                yield return Wait("projectile instance source registered by product", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == instanceActor)
                        { instanceActorNetworkId = Convert.ToInt32(entry.Key); return true; }
                    return false;
                }, 10f);
            }
            WriteProjectileInstanceEvidence("PENDING_OBSERVATION");
            yield return Barrier("projectile-instance-ready");
            yield return Barrier("projectile-instance-lane-" + instanceLaneCandidate.ToString(CultureInfo.InvariantCulture));
            instanceChecks.Clear();
            instanceEventRows.Clear();
            instanceFrameRows.Clear();
            instanceRows = 0;
            instanceDrops = 0;
            instancePhase = 1;
            instanceStarted = Time.realtimeSinceStartup;
            yield return new WaitForSeconds(2f);
            yield return Barrier("projectile-instance-idle");
            // 双端观察者已移到弹道外并完成同步，再用真实物理复验，不能把初始站位当环境障碍。
            instancePositiveClearance = InstanceClearance(room, instanceFirePoint, instanceAxis);
            instanceNegativeClearance = InstanceClearance(room, instanceFirePoint, -instanceAxis);
            instanceArenaValidated = instancePositiveClearance >= instanceRequiredClearance
                && instanceNegativeClearance >= instanceRequiredClearance;
            InstanceFatal(instanceArenaValidated, "FAIL_ARENA", "projectile instance final arena clearance positive="
                + instancePositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " negative="
                + instanceNegativeClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + instanceRequiredClearance.ToString("F3", CultureInfo.InvariantCulture) + " room=" + instanceRoomName);
            instancePhase = 2;
            instanceStarted = Time.realtimeSinceStartup;
            instanceObservationStartedTick = Stopwatch.GetTimestamp();
            float started = Time.realtimeSinceStartup;
            if (role == "A")
            {
                instanceSourceObject = new GameObject("etgm-projectile-instance-source");
                instanceSourceObject.transform.position = new Vector3(instanceFirePoint.x, instanceFirePoint.y, 0f);
                instanceSourceObject.transform.rotation = Quaternion.Euler(0f, 0f,
                    Mathf.Atan2(instanceAxis.y, instanceAxis.x) * Mathf.Rad2Deg + 90f);
                instanceSource = instanceSourceObject.AddComponent<BulletScriptSource>();
                instanceSource.BulletManager = instanceActor.bulletBank;
                instanceSource.BulletScript = selector;
                instanceCaptureArmed = true;
                instanceActor.bulletBank.OnBulletSpawned += OnInstanceBulletSpawned;
                try { instanceSource.Initialize(); }
                finally { instanceCaptureArmed = false; }
                instanceRootEndedImmediately = instanceSource.IsEnded;
                InstanceRefreshWorldIds();
                for (int i = 0; i < instanceProjectiles.Count && i < instanceClearances.Count; i++)
                    instanceClearances[i] = InstanceClearance(room, instanceFirePoint, instanceFlights[i]);
                Log("PROJECTILE-INSTANCE fired bullets=" + instanceBullets.Count
                    + " rootEnded=" + instanceRootEndedImmediately);
                for (int i = 0; i < instanceBullets.Count; i++)
                    Log("PROJECTILE-INSTANCE bullet " + i + " id=" + instanceWorldIds[i]
                        + " tick=" + instanceBullets[i].Tick + " speed=" + instanceBullets[i].Speed
                        + " direction=" + instanceBullets[i].Direction
                        + " prefab=" + instanceProjectiles[i].name
                        + " owner=" + (instanceProjectiles[i].Owner == null ? "null" : instanceProjectiles[i].Owner.name));
            }
            float missingUntil = Time.realtimeSinceStartup + 2f;
            while (role == "A" && InstanceMissingWorldIds() && Time.realtimeSinceStartup < missingUntil)
            {
                InstanceRefreshWorldIds();
                yield return null;
            }
            if (role == "A") InstanceRefreshWorldIds();
            while (Time.realtimeSinceStartup - started < seconds)
            {
                if (role == "A" && InstanceAllEnded()) break;
                if (role != "A" && InstanceReplicasDrained()) break;
                // The game re-applies real health itself after a floor/session reset, so a change made
                // once at setup does not survive the window. Re-assert every frame.
                InstanceApplyFixtureHealth();
                yield return null;
            }
            InstanceRecordFixtureHealth();
            if (role != "A")
            {
                float drainUntil = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < drainUntil && InstanceTrackedReplicasPresent()) yield return null;
            }
            instancePhase = 3;
            yield return new WaitForSeconds(3f);
            InstanceCollectChecks();
            WriteProjectileInstanceEvidence(instanceFailures == 0 ? "OBSERVED_PENDING_CHECKS" : instanceStatus);
            yield return Barrier("projectile-instance-evidence");
            instanceStatus = instanceFailures == 0 ? "OBSERVED_REVIEW_REQUIRED" : instanceStatus;
            WriteProjectileInstanceEvidence(instanceStatus);
            Check(instanceFailures == 0, "projectile instance native observation checks "
                + (instanceFirstFailure == null ? string.Empty : instanceFirstFailure));
            instancePhase = 0;
            yield return Barrier("projectile-instance-complete");
        }
        finally
        {
            instancePhase = 0;
            if (instanceStatus == null) instanceStatus = instanceObservationStartedTick == 0
                ? "NOT_OBSERVED" : "FAIL_OR_INTERRUPTED";
            try
            {
                if (instanceActor != null && instanceActor.bulletBank != null)
                    instanceActor.bulletBank.OnBulletSpawned -= OnInstanceBulletSpawned;
                instanceCaptureArmed = false;
                if (instanceSourceObject != null) UnityEngine.Object.Destroy(instanceSourceObject);
                instanceSourceObject = null;
                instanceSource = null;
                if (instanceActor != null) UnityEngine.Object.Destroy(instanceActor.gameObject);
                instanceActor = null;
                instanceClearanceTargets = null;
                fixtureHealthRestored = InstanceRestoreFixtureHealth();
            }
            finally
            {
                WriteProjectileInstanceEvidence(instanceStatus);
            }
        }
    }

    // 真实登记补取：只读产品自己的 hostProjectileIds，绝不写产品字典、不做伪登记。
    private void InstanceRefreshWorldIds()
    {
        if (instanceProjectiles.Count == 0) return;
        IDictionary<Projectile, uint> worldIds = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        if (worldIds == null) return;
        for (int i = 0; i < instanceProjectiles.Count && i < instanceWorldIds.Count; i++)
        {
            if (instanceWorldIds[i] != 0u) continue;
            uint id;
            if (worldIds.TryGetValue(instanceProjectiles[i], out id))
            {
                instanceWorldIds[i] = id;
                RecordInstanceEvent(i, "world_registered", null, Stopwatch.GetTimestamp());
            }
        }
    }

    private bool InstanceMissingWorldIds()
    {
        if (instanceProjectiles.Count != 2) return true;
        for (int i = 0; i < instanceWorldIds.Count; i++) if (instanceWorldIds[i] == 0u) return true;
        return false;
    }

    private bool InstanceAllEnded()
    {
        if (instanceBullets.Count != 2) return false;
        for (int i = 0; i < instanceEnded.Count; i++) if (!instanceEnded[i]) return false;
        return true;
    }

    private bool InstanceTrackedReplicasPresent()
    {
        for (int i = 0; i < instanceReplicaOrder.Count; i++)
            if (!instanceReplicaRemoved.Contains(instanceReplicaOrder[i])) return true;
        return false;
    }

    private bool InstanceReplicasDrained()
    {
        return instanceReplicaOrder.Count >= 2 && !InstanceTrackedReplicasPresent();
    }

    private void ObserveProjectileInstanceFrame()
    {
        if (CrazySpinMode) { ObserveCrazySpinFrame(); return; }
        if (BulletKingMode) { ObserveBulletKingFrame(); return; }
        if (instancePhase == 0) return;
        instanceWatchTicks = Stopwatch.GetTimestamp();
        try
        {
            // g168: the red shotgun entry needs the replica direction (its spread) alongside the
            // shared position tracking, so it has its own observer pair; every other admitted
            // instance keeps the shared Bashellisk observers untouched.
            // g197 (#33): the pressure entry has its own pair on both sides as well, so its
            // performance measurement writes no per-bullet trajectory rows while its motion
            // measurement samples a bounded, deterministic set of volleys.
            if (role == "A")
            {
                if (RedShotgunMode) ObserveRedShotgunBullets();
                else if (BashelliskPressureMode) ObserveBashelliskPressureFrame();
                else ObserveInstanceBullets();
            }
            else
            {
                if (BashelliskPressureMode) ObserveBashelliskPressureFrame();
                else
                {
                    if (!RedShotgunMode || redShotgunMotion) ObserveInstanceReplicas();
                    if (RedShotgunMode) ObserveRedShotgunReplicas();
                }
            }
        }
        catch (Exception error)
        {
            instanceDrops++;
            if (instanceFirstFailure == null) instanceFirstFailure = "frame observation " + error.Message;
            Log("PROJECTILE-INSTANCE observation-error " + error);
        }
    }

    private void ObserveInstanceBullets()
    {
        if (instanceBullets.Count == 0) return;
        InstanceRefreshWorldIds();
        float seconds = Time.realtimeSinceStartup - instanceStarted;
        for (int i = 0; i < instanceBullets.Count; i++)
        {
            Bullet bullet = instanceBullets[i];
            if (bullet == null || instanceEnded[i]) continue;
            Projectile projectile = i < instanceProjectiles.Count ? instanceProjectiles[i] : null;
            int tickValue = bullet.Tick;
            float axis = Vector2.Dot(bullet.Position - instanceFirePoint, instanceAxis);
            string separation = "-";
            if (instanceBullets.Count == 2 && i == 0 && instanceBullets[1] != null)
                separation = Vector2.Distance(bullet.Position, instanceBullets[1].Position)
                    .ToString("F5", CultureInfo.InvariantCulture);
            bool alive = projectile != null;
            string rigidX = "-", rigidY = "-", rigidVX = "-", rigidVY = "-";
            string spriteX = "-", spriteY = "-", renderEnabled = "-";
            Vector2 rigid = Vector2.zero;
            if (alive)
            {
                rigid = projectile.specRigidbody.UnitCenter;
                rigidX = rigid.x.ToString("F5", CultureInfo.InvariantCulture);
                rigidY = rigid.y.ToString("F5", CultureInfo.InvariantCulture);
                rigidVX = projectile.specRigidbody.Velocity.x.ToString("F5", CultureInfo.InvariantCulture);
                rigidVY = projectile.specRigidbody.Velocity.y.ToString("F5", CultureInfo.InvariantCulture);
                Vector3 render = projectile.sprite != null ? projectile.sprite.transform.position : projectile.transform.position;
                spriteX = render.x.ToString("F5", CultureInfo.InvariantCulture);
                spriteY = render.y.ToString("F5", CultureInfo.InvariantCulture);
                renderEnabled = projectile.sprite != null && projectile.sprite.renderer != null
                    && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy ? "1" : "0";
            }
            if (instanceFrameRows.Count >= InstanceMaximumRows) { instanceDrops++; return; }
            instanceRows++;
            instanceFrameRows.Add(role + "\tnative\t" + Time.frameCount + "\t"
                + seconds.ToString("F4", CultureInfo.InvariantCulture)
                + "\t" + instancePhase + "\t" + InstancePhaseLabel(tickValue)
                + "\t" + i + "\t" + instanceWorldIds[i].ToString(CultureInfo.InvariantCulture)
                + "\t" + tickValue + "\t" + bullet.Speed.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + bullet.Direction.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + axis.ToString("F5", CultureInfo.InvariantCulture) + "\t" + separation
                + "\t" + bullet.Position.x.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + bullet.Position.y.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + bullet.PredictedPosition.x.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + bullet.PredictedPosition.y.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + rigidX + "\t" + rigidY + "\t" + rigidVX + "\t" + rigidVY
                + "\t" + spriteX + "\t" + spriteY + "\t" + renderEnabled
                + "\t" + (bullet.Destroyed ? "1" : "0")
                + "\t" + instanceWatchTicks.ToString(CultureInfo.InvariantCulture));
            InstanceObserveBulletTick(i, bullet, tickValue, bullet.Position, alive, rigid);
        }
    }

    // 逐 tick 对照原始脚本的真实反向轨迹，并检查零速附近和反向拐点没有瞬移。
    private void InstanceObserveBulletTick(int index, Bullet bullet, int tickValue, Vector2 position, bool alive, Vector2 rigid)
    {
        instanceMinimumSpeed[index] = Mathf.Min(instanceMinimumSpeed[index], bullet.Speed);
        instanceMaximumSpeed[index] = Mathf.Max(instanceMaximumSpeed[index], bullet.Speed);
        instanceExcursion[index] = Mathf.Max(instanceExcursion[index], Vector2.Dot(position - instanceFirePoint, instanceFlights[index]));
        if (tickValue >= 0)
        {
            int sign = bullet.Speed < 0f ? -1 : bullet.Speed > 0f ? 1 : 0;
            if (sign < 0 && instanceSpeedSign[index] >= 0) instanceReverseSegments[index]++;
            if (sign != 0) instanceSpeedSign[index] = sign;
            if (instanceFirstTick[index] < 0) instanceFirstTick[index] = tickValue;
            instanceLastTick[index] = Mathf.Max(instanceLastTick[index], tickValue);
            instanceProfileRows[index]++;
            if (instanceDrySpeeds != null && tickValue < instanceDrySpeeds.Length)
            {
                if (Mathf.Abs(bullet.Speed - instanceDrySpeeds[tickValue]) > 0.0001f) instanceProfileMismatch[index]++;
            }
            else instanceProfileMismatch[index]++;
        }
        if (instancePreviousTick[index] < 0)
        {
            instancePreviousTick[index] = tickValue;
            instancePreviousPosition[index] = position;
            instancePreviousRigid[index] = rigid;
            instancePreviousPredicted[index] = bullet.PredictedPosition;
            return;
        }
        int advanced = Mathf.Max(0, tickValue - instancePreviousTick[index]);
        float travelBound = instanceDryMaximumSpeed * (advanced + 1f) / 60f;
        float scriptBound = travelBound + 0.05f;
        float moved = Vector2.Distance(position, instancePreviousPosition[index]);
        Vector2 predicted = bullet.PredictedPosition;
        float predictionBound = instanceDryMaximumSpeed / 60f + 0.0001f;
        bool predictionJump = Vector2.Distance(predicted, position) > predictionBound;
        bool rigidJump = false;
        // g202 (#36): default true, so a bullet whose projectile is already gone is still judged by its
        // script position only (a destroyed rigidbody is never read and never counted as motion).
        bool rigidStill = true;
        if (alive)
        {
            PhysicsEngine physics = PhysicsEngine.Instance;
            if (physics == null || physics.PixelsPerUnit <= 0)
                throw new InvalidOperationException("WaveBullet observation requires a valid physics pixel scale.");
            // 原版物理积分与观察均在 LateUpdate；本弹固定中心按预测位置取整，
            // 不把追赶上一帧预测位置的位移误套为当前脚本 tick 的位移。
            float pixelTolerance = 0.5f / physics.PixelsPerUnit + 0.0001f;
            Vector2 previousPredicted = instancePreviousPredicted[index];
            bool previousValid = Vector2.Distance(previousPredicted, instancePreviousPosition[index]) <= predictionBound;
            bool rigidAtPrevious = previousValid
                && Mathf.Abs(rigid.x - previousPredicted.x) <= pixelTolerance
                && Mathf.Abs(rigid.y - previousPredicted.y) <= pixelTolerance;
            bool rigidAtCurrent = !predictionJump
                && Mathf.Abs(rigid.x - predicted.x) <= pixelTolerance
                && Mathf.Abs(rigid.y - predicted.y) <= pixelTolerance;
            // g203 (#36): a rigidbody that did not move cannot be a rigid jump. The engine's own hit
            // pause leaves the visible body where the pause started while the script has already advanced
            // one tick, so the first moving sample after a pause finds the body neither at the previous
            // nor at the current prediction although it never moved. Measured on the red shotgun entry
            // (frames 2799-2803): that recovery sample produced one teleport per bullet. Only samples in
            // which the body really moved are judged by the prediction pair; the script displacement and
            // prediction branches above are unchanged for every moving sample.
            rigidStill = Vector2.Distance(rigid, instancePreviousRigid[index]) <= pixelTolerance;
            rigidJump = !rigidStill && !rigidAtPrevious && !rigidAtCurrent;
        }
        // g202 (#36): a sample in which the script tick did not advance, the script position did not move
        // AND the visible rigidbody did not move is a paused frame, not a jump. Measured on this entry:
        // the middle shot of a volley hit the player, and the game's own hit pause then froze every live
        // projectile for 18 consecutive samples (tick 56 and the position identical on all four
        // survivors). During that pause the rigidbody sits a whole pixel behind the frozen prediction, so
        // "neither at the previous nor at the current prediction" fired once per paused frame and was
        // reported as 18 teleports per bullet. Nothing is widened here: the position, prediction and
        // rigidbody tests are unchanged for every sample that moved, and a rigidbody that moves while the
        // script is frozen is still judged (rigidStill is false, so the sample is not a pause). The two
        // outcomes are published separately (stallFrames / maximumStep) so a real jump stays visible.
        bool paused = advanced == 0 && moved == 0f && rigidStill;
        if (paused) instanceStallFrames[index]++;
        instanceMaximumStep[index] = Mathf.Max(instanceMaximumStep[index], moved);
        if (!paused && (moved > scriptBound || predictionJump || rigidJump)) instanceTeleports[index]++;
        instancePreviousPosition[index] = position;
        instancePreviousPredicted[index] = predicted;
        if (alive) instancePreviousRigid[index] = rigid;
        instancePreviousTick[index] = tickValue;
    }

    private void ObserveInstanceReplicas()
    {
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("remoteProjectileIds");
        float seconds = Time.realtimeSinceStartup - instanceStarted;
        instanceReplicaScratch.Clear();
        instanceReplicaPositions.Clear();
        foreach (KeyValuePair<Projectile, uint> pair in ids)
        {
            instanceReplicaScratch.Add(pair.Key);
            instanceReplicaPositions.Add(Vector2.zero);
        }
        for (int i = 0; i < instanceReplicaScratch.Count; i++)
        {
            Projectile projectile = instanceReplicaScratch[i];
            if (projectile == null) continue;
            uint id;
            if (!ids.TryGetValue(projectile, out id)) continue;
            Vector2 position = projectile.specRigidbody.UnitCenter;
            instanceReplicaPositions[i] = position;
            instanceReplicaLastPosition[id] = position;
            if (!instanceReplicaFirstFrame.ContainsKey(id))
            {
                instanceReplicaOrder.Add(id);
                instanceReplicaFirstFrame[id] = Time.frameCount;
                instanceReplicaRows[id] = 0;
                instanceReplicaReversals[id] = 0;
                instanceReplicaPreviousAxis[id] = 0f;
                instanceReplicaDirection[id] = 0;
                instanceReplicaMinimumAxis[id] = float.MaxValue;
                instanceReplicaMaximumAxis[id] = float.MinValue;
                RecordInstanceReplicaEvent(id, "replica_appear", position);
                Log("PROJECTILE-INSTANCE replica id=" + id + " frame=" + Time.frameCount + " position=" + Vec(position));
            }
            instanceReplicaLastFrame[id] = Time.frameCount;
            instanceReplicaRows[id] = instanceReplicaRows[id] + 1;
            float axis = Vector2.Dot(position - instanceFirePoint, instanceAxis);
            if (instanceReplicaRows[id] > 1)
            {
                int direction = axis > instanceReplicaPreviousAxis[id] + 0.0005f ? 1
                    : axis < instanceReplicaPreviousAxis[id] - 0.0005f ? -1 : 0;
                int previous;
                if (direction != 0 && instanceReplicaDirection.TryGetValue(id, out previous) && previous != 0 && direction != previous)
                    instanceReplicaReversals[id] = instanceReplicaReversals[id] + 1;
                if (direction != 0) instanceReplicaDirection[id] = direction;
            }
            instanceReplicaPreviousAxis[id] = axis;
            instanceReplicaMinimumAxis[id] = Mathf.Min(instanceReplicaMinimumAxis[id], axis);
            instanceReplicaMaximumAxis[id] = Mathf.Max(instanceReplicaMaximumAxis[id], axis);
            string separation = "-";
            for (int j = 0; j < instanceReplicaScratch.Count; j++)
                if (j != i && instanceReplicaScratch[j] != null && instanceReplicaPositions[j] != Vector2.zero)
                {
                    separation = Vector2.Distance(position, instanceReplicaPositions[j]).ToString("F5", CultureInfo.InvariantCulture);
                    break;
                }
            if (instanceFrameRows.Count >= InstanceMaximumRows) { instanceDrops++; return; }
            instanceRows++;
            instanceFrameRows.Add(role + "\treplica\t" + Time.frameCount + "\t"
                + seconds.ToString("F4", CultureInfo.InvariantCulture) + "\t" + instancePhase + "\t-"
                + "\t-\t" + id.ToString(CultureInfo.InvariantCulture)
                + "\t-\t" + projectile.specRigidbody.Velocity.magnitude.ToString("F5", CultureInfo.InvariantCulture)
                + "\t-\t" + axis.ToString("F5", CultureInfo.InvariantCulture) + "\t" + separation
                + "\t" + position.x.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + position.y.ToString("F5", CultureInfo.InvariantCulture)
                + "\t-\t-\t" + position.x.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + position.y.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + projectile.specRigidbody.Velocity.x.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + projectile.specRigidbody.Velocity.y.ToString("F5", CultureInfo.InvariantCulture)
                + "\t" + (projectile.sprite != null ? projectile.sprite.transform.position.x.ToString("F5", CultureInfo.InvariantCulture) : "-")
                + "\t" + (projectile.sprite != null ? projectile.sprite.transform.position.y.ToString("F5", CultureInfo.InvariantCulture) : "-")
                + "\t" + (projectile.sprite != null && projectile.sprite.renderer != null
                    && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy ? "1" : "0")
                + "\t-"
                + "\t" + instanceWatchTicks.ToString(CultureInfo.InvariantCulture));
        }
        for (int i = 0; i < instanceReplicaOrder.Count; i++)
        {
            uint id = instanceReplicaOrder[i];
            if (instanceReplicaRemoved.Contains(id) || instanceReplicaLastFrame[id] == Time.frameCount) continue;
            instanceReplicaRemoved.Add(id);
            Vector2 position;
            if (!instanceReplicaLastPosition.TryGetValue(id, out position)) position = Vector2.zero;
            RecordInstanceReplicaEvent(id, "replica_remove", position);
            Log("PROJECTILE-INSTANCE replica-remove id=" + id + " frame=" + Time.frameCount);
        }
    }

    private void InstanceCollectChecks()
    {
        int ended = 0, vanished = 0, collided = 0;
        for (int i = 0; i < instanceBullets.Count; i++)
        {
            if (!instanceEnded[i]) continue;
            ended++;
            if (instanceEnds[i] == "script_vanish") vanished++;
            else if (instanceEnds[i].Contains("HitRigidbody") || instanceEnds[i].Contains("HitTile")) collided++;
        }
        InstanceCheck(instanceDryReverseSegments == 2,
            "original configured script still produces the two documented reverse phases observed="
            + instanceDryReverseSegments, "NOT_OBSERVED");
        if (role == "A")
        {
            InstanceCheck(instanceBullets.Count == 2, "native bullet capture count=" + instanceBullets.Count, "NOT_OBSERVED");
            bool types = instanceBullets.Count == 2;
            for (int i = 0; i < instanceBullets.Count && types; i++)
                types = instanceBullets[i] != null && instanceBullets[i].GetType().DeclaringType != null
                    && instanceBullets[i].GetType().DeclaringType.Name == InstanceScriptType;
            InstanceCheck(types, "both native bullets are original " + InstanceScriptType + " instances", "NOT_OBSERVED");
            bool ids = instanceBullets.Count == 2;
            for (int i = 0; i < instanceWorldIds.Count && ids; i++) ids = instanceWorldIds[i] != 0u;
            InstanceCheck(ids, "both native bullets have real host world IDs " + Vec(instanceWorldIds), "NOT_OBSERVED");
            bool directions = instanceBullets.Count == 2;
            for (int i = 0; i < instanceBullets.Count && directions; i++)
            {
                if (instanceDryDirections == null || i >= instanceDryDirections.Length) { directions = false; break; }
                float expected = Mathf.Atan2(instanceAxis.y, instanceAxis.x) * Mathf.Rad2Deg + 90f + instanceDryDirections[i];
                directions = Mathf.Abs(Mathf.DeltaAngle(instanceBullets[i].Direction, expected)) <= 0.001f;
            }
            InstanceCheck(directions, "the pair keeps the original configured relative directions", "FAIL_SCRIPT_PROFILE");
            bool initial = instanceBullets.Count == 2 && instanceDryInitialSpeeds != null;
            for (int i = 0; i < instanceBullets.Count && initial; i++)
                initial = instanceInitialTick[i] == 0 && i < instanceDryInitialSpeeds.Length
                    && Mathf.Abs(instanceInitialSpeed[i] - instanceDryInitialSpeeds[i]) <= 0.0001f;
            InstanceCheck(initial, "both native tick-zero states match the original dry initial speeds", "FAIL_SCRIPT_PROFILE");
            InstanceCheck(ended == 2, "both native bullets reached a real end event ended=" + ended, "NOT_OBSERVED");
            InstanceCheck(vanished == 2, "both native bullets ended through the real script Vanish vanished="
                + vanished + " collided=" + collided, "FAIL_ARENA");
            for (int i = 0; i < instanceBullets.Count; i++)
                InstanceCheck(instanceProfileRows[i] > 1 && instanceProfileMismatch[i] == 0, "bullet " + i + " matches the original per-tick profile mismatches="
                    + instanceProfileMismatch[i] + " rows=" + instanceProfileRows[i], "FAIL_SCRIPT_PROFILE");
            for (int i = 0; i < instanceBullets.Count; i++)
                InstanceCheck(instanceTeleports[i] == 0, "bullet " + i + " keeps continuous motion at zero speed and reversals teleports="
                    + instanceTeleports[i], "FAIL_SCRIPT_PROFILE");
            for (int i = 0; i < instanceBullets.Count; i++)
                InstanceCheck(instanceReverseSegments[i] == instanceDryReverseSegments,
                    "bullet " + i + " shows the original " + instanceDryReverseSegments + " reverse phases observed="
                    + instanceReverseSegments[i], "FAIL_SCRIPT_PROFILE");
            for (int i = 0; i < instanceBullets.Count; i++)
                InstanceCheck(instanceExcursion[i] + InstanceSafetyMargin <= instanceClearances[i],
                    "bullet " + i + " stayed inside its measured arena lane excursion="
                    + instanceExcursion[i].ToString("F3", CultureInfo.InvariantCulture) + " clearance="
                    + instanceClearances[i].ToString("F3", CultureInfo.InvariantCulture), "FAIL_ARENA");
        }
        else
        {
            InstanceCheck(instanceReplicaOrder.Count == 2,
                "client observed exactly two replica world IDs order=" + Vec(instanceReplicaOrder), "NOT_OBSERVED");
            int drained = 0;
            for (int i = 0; i < instanceReplicaOrder.Count; i++)
                if (instanceReplicaRemoved.Contains(instanceReplicaOrder[i])) drained++;
            InstanceCheck(drained == instanceReplicaOrder.Count,
                "client replicas drained after the source ended drained=" + drained, "NOT_OBSERVED");
        }
        InstanceCheck(instanceDrops == 0, "bounded observation rows have no overflow drops=" + instanceDrops, "NOT_OBSERVED");
    }

    private string Vec(List<uint> values)
    {
        string text = string.Empty;
        for (int i = 0; i < values.Count; i++)
            text += (i == 0 ? string.Empty : ";") + values[i].ToString(CultureInfo.InvariantCulture);
        return text.Length == 0 ? "-" : text;
    }

    [Serializable]
    private sealed class ProjectileInstanceCheck
    {
        public string name, status;
        public bool passed;
    }

    [Serializable]
    private sealed class ProjectileInstanceBullet
    {
        public int ordinal, initialTick, firstTick, lastTick, profileRows, profileMismatches, teleports, reverseSegments;
        // g202 (#36): the two halves of the continuity observation, published so a jump and a paused
        // frame can be told apart from the evidence instead of from the reader's assumption.
        public int stalls;
        public float maximumStep;
        public long worldId;
        public float direction, excursion, clearance, minimumSpeed, maximumSpeed;
        public string end, engineEnds, prefab, owner, ownerName, sprite, components;
        public float prefabSpeed, prefabDamage, prefabRange, force, enemyBulletSpeedMultiplier, timeScale;
        public float initialSpeed, initialDirection;
        public bool rendererVisible;
    }

    [Serializable]
    private sealed class ProjectileInstanceReplica
    {
        public int firstFrame, lastFrame, rows, reversals;
        public long worldId;
        public bool removed;
        public float minimumAxis, maximumAxis;
    }

    [Serializable]
    private sealed class ProjectileInstanceEvidence
    {
        public int schema, issue, actorNetworkId, attackBehaviors, dryTicks, dryReverseSegments, rows, drops, failures;
        public int laneCandidate, laneCandidates, laneScans;
        public string instanceId, role, status, boundary, room, selector, selectorSource, enemyGuid, sourcePrefab, bankName;
        public string dryPhaseSpans;
        public string timestampClock;
        public long stopwatchFrequency, observationStartedTick;
        public float[] dryInitialSpeeds, dryInitialDirections;
        public float positiveClearance, negativeClearance, requiredClearance, observerClearance, dryExcursion, dryMaximumSpeed;
        public float[] axis = new float[2];
        public float[] firePoint = new float[2];
        public bool arenaValidated, rootEndedImmediately;
        // Fixture health: the observer's HP was raised to this value for the duration of the run so a
        // probe-driven bullet cannot down the observer before the evidence window closes, and restored at
        // teardown. Not a difficulty change (official character config, damage, collision and authority
        // logic are all untouched); it is published so the receipt can state the amount and its scope.
        public float fixtureHealthMaximum;
        public bool fixtureHealthAdjusted, fixtureHealthRestored;
        // How many PlayerControllers this peer really raised, and the ceiling each one actually reported
        // at the end of the window. A peer whose own co-op character was missed shows up here as a
        // maximum that is not fixtureHealthMaximum.
        public int fixtureHealthPlayers;
        public float[] fixtureHealthObserved;
        // g168 red shotgun: the real volley schedule this run produced, its native tick clock and
        // the aimed/relative geometry measured from the original class, plus the load-window frame
        // span the pressure observation really covered. All of these are null/zero for instances
        // that do not use them, so the shared evidence contract is unchanged for Bashellisk.
        public string waveMode, scheduleClock, waveSchedule;
        public int volleyCount, volleysDispatched, volleySize, waveSpacingTicks, waveLifetimeTicks;
        public int scheduleFinalTick, scheduleScriptTicksAtEnd;
        public bool scheduleTicksCoverLifetime, scheduleDrained, scheduleInterrupted;
        public float scheduleLoadSeconds;
        public string scheduleFailure;
        public int scheduleLoadFirstFrame, scheduleLoadLastFrame;
        public float[] aimedRelativeAnglesDegrees;
        public float aimedSpeed;
        // #36 diagnosis: the entries' own self-spawn census -- how many projectiles the fixture's
        // own source really made the engine create, counted at the fixture's native creation
        // callback and independent of the network side. It is a diagnostic published BESIDE the
        // network-side count, never a pass condition and never a fail condition; it stays 0 for
        // every entry that does not fill it, so the shared contract is unchanged elsewhere.
        public int instanceSelfSpawned;
        // g197 (#33) pressure entry: what the repeated-volley load really produced on this peer. The
        // per-bullet IDs live in `bullets`/`replicas`; these fields are the load-level numbers and
        // the load-window frame distribution of the shared low-overhead probe series. They stay
        // null/zero for every other instance entry, so the shared evidence shape is unchanged.
        public string pressureObservation;
        public int requestedVolleys, peakAlive, motionSampleStride, overlapTransitions;
        public int loadFrames, loadFramesOver50, loadFramesOver100;
        public float loadP50Ms, loadP95Ms, loadP99Ms, loadMaximumMs;
        // g202 (#36): the red shotgun client's spread diagnosis, in the same shared evidence the peer
        // identity check already reads. `clientSpreadVolleys` is how many real volleys could be grouped
        // by their host world IDs, `clientSpreadStepError` the worst deviation from the original
        // 6-degree step inside a volley, `clientSpreadDrift` the worst direction change one replica
        // showed during its own flight (re-aiming), and `clientSpreadCentres` the per-volley centre
        // directions the client really measured. They stay 0 for every other entry.
        public int clientSpreadVolleys, clientSpreadReplicas, clientSpreadUnmeasured;
        public float clientSpreadStepError, clientSpreadDrift, clientSpreadMinimumCentre, clientSpreadMaximumCentre;
        public float[] clientSpreadCentres;
        public bool clientSpreadPassed;
        public string clientSpreadFailure;
        // g138 fixture arena: requested by this launch, the generated room is this fixture's own
        // prototype and the floor's entrance, and the peers agree on prototype identity/index/layout.
        public bool arenaRequested, arenaIdentityOk, arenaEntrance;
        public string arenaIdentity, arenaProblem, arenaLayoutHash;
        public int arenaRoomIndex, arenaPrototypeIndex, arenaOpenCells, arenaTotalCells;
        public string arenaOwnership;
        public ProjectileInstanceBullet[] bullets;
        public ProjectileInstanceReplica[] replicas;
        public ProjectileInstanceCheck[] checks;
    }

    // Fixture health. Every PlayerController this peer owns is raised, not just PrimaryPlayer: a
    // co-op peer's own character is a different PlayerController, and leaving it at its real 3 hearts
    // is what let a probe-driven bullet end a run. The originals are captured per player here and
    // restored at teardown. See the InstanceFixtureHealth comment for why this is re-applied per frame.
    private void InstanceCaptureFixtureHealth()
    {
        fixtureHealthPlayers.Clear();
        fixtureHealthOriginalMaximum.Clear();
        fixtureHealthOriginalHealth.Clear();
        fixtureHealthObserved.Clear();
        fixtureHealthRaised.Clear();
        fixtureHealthAdjusted = false;
        fixtureHealthRestored = false;
        fixtureHealthCaptured = true;
        // Awake runs before the game manager exists on a fresh launch: HasInstance is the safe probe (the
        // same one the per-frame dispatch uses). No players yet simply means every player is adopted later,
        // and adoption captures each one before it is raised, so nothing is lost by capturing zero here.
        GameManager manager = GameManager.HasInstance ? GameManager.Instance : null;
        if (manager == null || manager.AllPlayers == null) return;
        for (int i = 0; i < manager.AllPlayers.Length; i++)
        {
            PlayerController candidate = manager.AllPlayers[i];
            if (candidate == null || candidate.healthHaver == null) continue;
            fixtureHealthPlayers.Add(candidate);
            fixtureHealthOriginalMaximum.Add(candidate.healthHaver.GetMaxHealth());
            fixtureHealthOriginalHealth.Add(candidate.healthHaver.GetCurrentHealth());
            fixtureHealthObserved.Add(candidate.healthHaver.GetMaxHealth());
            fixtureHealthRaised.Add(false);
        }
        // Capture ONLY. Raising happens exclusively in InstanceApplyFixtureHealth, which adopts a player
        // (taking its then-current value as the original) before it raises it, so the value the game set
        // before this probe touched anything is what teardown restores. This runs from Awake, before any
        // driver's own setup can raise a player and be mistaken for an original.
        fixtureHealthAdjusted = fixtureHealthPlayers.Count > 0;
        Log("PROJECTILE-INSTANCE fixture-health captured players=" + fixtureHealthPlayers.Count);
    }

    // The single entry point every driver uses instead of raising its own player. It arms the shared
    // per-frame path and raises through InstanceApplyFixtureHealth, so "capture before raise" is a
    // property of the construction rather than a rule each driver has to remember. Idempotent: a driver
    // that requests twice (or that the probe already armed) raises the same per-player originals once.
    private void RequestFixtureHealth()
    {
        fixtureHealthArmed = true;
        if (!fixtureHealthCaptured) InstanceCaptureFixtureHealth();
        InstanceApplyFixtureHealth();
        Log("PROJECTILE-INSTANCE fixture-health requested maximum="
            + InstanceFixtureHealth.ToString("F1", CultureInfo.InvariantCulture)
            + " noRefill=" + (InstanceFixtureHealthNoRefill ? "1" : "0")
            + " players=" + fixtureHealthPlayers.Count);
    }

    // Raised on every frame of the window, because the game's own PlayerController.HealthChanged
    // re-applies the real value after a floor or session reset and would otherwise undo this. Once a
    // driver has requested the fixture window this is unconditional per frame: it is deliberately not
    // gated on instancePhase or on any driver's own window flag, because the drivers that need it
    // (BlueShotgun / MineFlayer / GatlingGull / TankTreader / Shotgrub ...) never set instancePhase.
    private void InstanceApplyFixtureHealth()
    {
        if (!fixtureHealthArmed) return;
        InstanceAdoptNewFixturePlayers();
        for (int i = 0; i < fixtureHealthPlayers.Count; i++)
        {
            PlayerController candidate = fixtureHealthPlayers[i];
            if (candidate == null || candidate.healthHaver == null || !candidate.healthHaver.IsAlive) continue;
            if (InstanceFixtureHealthNoRefill)
            {
                if (candidate.healthHaver.GetMaxHealth() != InstanceFixtureHealth)
                {
                    candidate.healthHaver.SetHealthMaximum(InstanceFixtureHealth);
                    candidate.healthHaver.ForceSetCurrentHealth(InstanceFixtureHealth);
                }
                fixtureHealthRaised[i] = true;
                continue;
            }
            if (InstanceFixtureHealthOneShot && fixtureHealthRaised[i]) continue;
            if (candidate.healthHaver.GetMaxHealth() != InstanceFixtureHealth)
                candidate.healthHaver.SetHealthMaximum(InstanceFixtureHealth);
            // Keep the player topped up rather than only raising the ceiling: the ceiling alone still
            // lets accumulated damage down them across a long load window.
            if (candidate.healthHaver.GetCurrentHealth() < InstanceFixtureHealth)
                candidate.healthHaver.ForceSetCurrentHealth(InstanceFixtureHealth);
            fixtureHealthRaised[i] = true;
        }
    }

    // Adopt any PlayerController that did not exist when the run started. A co-op peer's own character
    // is created by the game's own join path, which on the client lands AFTER this fixture's setup: the
    // 2026-10-17 run raised B's player at setup and then watched the game set it back to its real 3
    // hearts the moment that character initialized. Re-scanning every frame is what actually covers it.
    // Originals are captured at adoption, so teardown still restores each player to its own value.
    private void InstanceAdoptNewFixturePlayers()
    {
        GameManager manager = GameManager.Instance;
        if (manager == null || manager.AllPlayers == null) return;
        for (int i = 0; i < manager.AllPlayers.Length; i++)
        {
            PlayerController candidate = manager.AllPlayers[i];
            if (candidate == null || candidate.healthHaver == null) continue;
            if (fixtureHealthPlayers.Contains(candidate)) continue;
            fixtureHealthPlayers.Add(candidate);
            fixtureHealthOriginalMaximum.Add(candidate.healthHaver.GetMaxHealth());
            fixtureHealthOriginalHealth.Add(candidate.healthHaver.GetCurrentHealth());
            fixtureHealthObserved.Add(candidate.healthHaver.GetMaxHealth());
            fixtureHealthRaised.Add(false);
            fixtureHealthAdjusted = true;
            Log("PROJECTILE-INSTANCE fixture-health adopted a player created after setup players="
                + fixtureHealthPlayers.Count);
        }
    }

    // What the window really ran at, per player, so a run that silently lost the raise is visible.
    private void InstanceRecordFixtureHealth()
    {
        for (int i = 0; i < fixtureHealthPlayers.Count && i < fixtureHealthObserved.Count; i++)
        {
            PlayerController candidate = fixtureHealthPlayers[i];
            if (candidate == null || candidate.healthHaver == null) continue;
            fixtureHealthObserved[i] = candidate.healthHaver.GetMaxHealth();
        }
    }

    private bool InstanceRestoreFixtureHealth()
    {
        bool restored = false;
        for (int i = 0; i < fixtureHealthPlayers.Count; i++)
        {
            PlayerController candidate = fixtureHealthPlayers[i];
            if (candidate == null || candidate.healthHaver == null || !candidate.healthHaver.IsAlive) continue;
            candidate.healthHaver.SetHealthMaximum(fixtureHealthOriginalMaximum[i]);
            candidate.healthHaver.ForceSetCurrentHealth(
                Mathf.Min(fixtureHealthOriginalHealth[i], candidate.healthHaver.GetCurrentHealth()));
            restored = true;
        }
        return restored && fixtureHealthPlayers.Count > 0;
    }

    private void WriteProjectileInstanceEvidence(string status)
    {
        string effective = string.IsNullOrEmpty(status)
            ? (instanceStatus == null ? "FAIL_OR_INTERRUPTED" : instanceStatus) : status;
        StringBuilder frames = new StringBuilder();
        frames.Append("role\tstage\tframe\tseconds\tphase\tscriptPhase\tordinal\tworldId\ttick\tspeed\tdirection"
            + "\taxisDist\tseparation\tbulletX\tbulletY\tpredictedX\tpredictedY\trigidX\trigidY\trigidVX\trigidVY"
            + "\tspriteX\tspriteY\trenderEnabled\tdestroyed\tstopwatchTicks\n");
        for (int i = 0; i < instanceFrameRows.Count; i++) frames.Append(instanceFrameRows[i]).Append('\n');
        File.WriteAllText(Path.Combine(output, "projectile-instance-frames.tsv"), frames.ToString());
        StringBuilder events = new StringBuilder();
        events.Append("role\tstage\tframe\tseconds\tevent\tordinal\tworldId\ttick\tspeed\tdirection\taxisDist"
            + "\tbulletX\tbulletY\trigidX\trigidY\tdetail\tstopwatchTicks\n");
        for (int i = 0; i < instanceEventRows.Count; i++) events.Append(instanceEventRows[i]).Append('\n');
        File.WriteAllText(Path.Combine(output, "projectile-instance-events.tsv"), events.ToString());
        ProjectileInstanceEvidence evidence = new ProjectileInstanceEvidence();
        evidence.schema = 1;
        evidence.instanceId = projectileInstanceId;
        evidence.issue = projectileInstanceIssue;
        evidence.role = role;
        evidence.status = effective;
        evidence.room = instanceRoomName;
        evidence.selector = instanceSelectorName;
        evidence.selectorSource = instanceSelectorSource;
        evidence.enemyGuid = RedShotgunMode ? instanceEnemyGuid : InstanceEnemyGuid;
        evidence.sourcePrefab = instanceActorName;
        evidence.bankName = instanceBankName;
        evidence.actorNetworkId = instanceActorNetworkId;
        evidence.attackBehaviors = instanceAttackBehaviors;
        evidence.laneCandidate = instanceLaneCandidate;
        evidence.laneCandidates = instanceLaneCandidates;
        evidence.laneScans = instanceLaneScans;
        evidence.positiveClearance = instancePositiveClearance;
        evidence.negativeClearance = instanceNegativeClearance;
        evidence.requiredClearance = instanceRequiredClearance;
        evidence.observerClearance = instanceObserverClearance;
        evidence.dryExcursion = instanceDryExcursion;
        evidence.dryMaximumSpeed = instanceDryMaximumSpeed;
        evidence.dryTicks = instanceDryTicks;
        evidence.dryReverseSegments = instanceDryReverseSegments;
        evidence.dryPhaseSpans = instanceDryPhaseSpans;
        evidence.dryInitialSpeeds = instanceDryInitialSpeeds;
        evidence.dryInitialDirections = instanceDryDirections;
        evidence.timestampClock = "Stopwatch.GetTimestamp; same-machine monotonic clock, not reset per peer";
        evidence.stopwatchFrequency = Stopwatch.Frequency;
        evidence.observationStartedTick = instanceObservationStartedTick;
        evidence.axis[0] = instanceAxis.x;
        evidence.axis[1] = instanceAxis.y;
        evidence.firePoint[0] = instanceFirePoint.x;
        evidence.firePoint[1] = instanceFirePoint.y;
        evidence.arenaValidated = instanceArenaValidated;
        evidence.fixtureHealthMaximum = InstanceFixtureHealth;
        evidence.fixtureHealthAdjusted = fixtureHealthAdjusted;
        evidence.fixtureHealthRestored = fixtureHealthRestored;
        evidence.fixtureHealthPlayers = fixtureHealthPlayers.Count;
        evidence.fixtureHealthObserved = fixtureHealthObserved.ToArray();
        evidence.rootEndedImmediately = instanceRootEndedImmediately;
        evidence.arenaRequested = instanceArenaRequested;
        evidence.arenaIdentityOk = instanceArenaIdentityOk;
        evidence.arenaEntrance = instanceArenaEntrance;
        evidence.arenaIdentity = instanceArenaIdentity;
        evidence.arenaProblem = instanceArenaProblem;
        evidence.arenaLayoutHash = instanceArenaLayoutHash;
        evidence.arenaRoomIndex = instanceArenaRoomIndex;
        evidence.arenaPrototypeIndex = instanceArenaPrototypeIndex;
        evidence.arenaOpenCells = instanceArenaOpenCells;
        evidence.arenaTotalCells = instanceArenaTotalCells;
        // g168: the red shotgun schedule identity. These stay null/zero for Bashellisk, so the
        // shared evidence shape is unchanged for the accepted instance.
        if (RedShotgunMode)
        {
            evidence.waveMode = redShotgunWaveMode;
            evidence.scheduleClock = redShotgunClockType;
            evidence.waveSchedule = redShotgunPlan == null ? null : (redShotgunPlan.mode + ";" + redShotgunPlan.waves
                + "volleys;" + redShotgunPlan.spacingTicks + "tickSpacing;" + redShotgunPlan.lifetimeTicks + "tickLifetime");
            evidence.volleyCount = redShotgunVolleys == null ? 0 : redShotgunVolleys.Count;
            evidence.volleysDispatched = redShotgunVolleys == null ? 0 : redShotgunVolleys.Count;
            // g201 (#36): the plan's own volley count and the load-level numbers were never published
            // for this entry (requestedVolleys/peakAlive/overlapTransitions stayed 0 because only the
            // pressure branch filled them), so "captured=3030/320, requestedVolleys=0" could not be
            // read as the defect it was. Published from the real plan and the real live census now.
            evidence.requestedVolleys = redShotgunPlan == null ? 0 : redShotgunPlan.RequestedVolleys;
            evidence.peakAlive = redShotgunPeakAlive;
            evidence.overlapTransitions = redShotgunOverlapTransitions;
            evidence.volleySize = RedShotgunVolley;
            evidence.waveSpacingTicks = redShotgunPlan == null ? 0 : redShotgunPlan.spacingTicks;
            evidence.waveLifetimeTicks = redShotgunPlan == null ? 0 : redShotgunPlan.lifetimeTicks;
            evidence.scheduleFinalTick = redShotgunFinalTick;
            evidence.scheduleScriptTicksAtEnd = redShotgunScriptTicksAtEnd;
            evidence.scheduleTicksCoverLifetime = redShotgunTicksCoverLifetime;
            evidence.scheduleDrained = redShotgunLoadDrained;
            evidence.scheduleInterrupted = redShotgunScheduleInterrupted;
            evidence.scheduleLoadSeconds = redShotgunLoadSeconds;
            evidence.scheduleFailure = redShotgunLoadFailure;
            evidence.scheduleLoadFirstFrame = redShotgunLoadFirstFrame;
            evidence.scheduleLoadLastFrame = redShotgunLoadLastFrame;
            evidence.aimedRelativeAnglesDegrees = redShotgunDryDirections;
            evidence.aimedSpeed = RedShotgunSpeed;
            // #36 diagnosis: the fixture's own self-spawn census, published beside the network-side
            // count so 0/5 can be read without conflating "the fixture never fired" (harness) with
            // "the product did not deliver/capture" (product). Diagnostic only.
            evidence.instanceSelfSpawned = instanceSelfSpawned;
            // g202 (#36): the load-window frame distribution, in the shared field group the Performance
            // axis reads. It is filled by WriteRedShotgunFrameTiming, which runs before this writer on
            // every status write; until then it stays 0 and is published as 0, never as a claim.
            evidence.loadFrames = redShotgunLoadFrames;
            evidence.loadFramesOver50 = redShotgunLoadOver50;
            evidence.loadFramesOver100 = redShotgunLoadOver100;
            evidence.loadP50Ms = redShotgunLoadP50;
            evidence.loadP95Ms = redShotgunLoadP95;
            evidence.loadP99Ms = redShotgunLoadP99;
            evidence.loadMaximumMs = redShotgunLoadMaximum;
            // g202 (#36): the client spread diagnosis. The authority has no replicas and publishes the
            // default (passed=false, zero volleys) rather than a fabricated green.
            if (redShotgunSpread != null)
            {
                evidence.clientSpreadPassed = redShotgunSpread.passed;
                evidence.clientSpreadVolleys = redShotgunSpread.measuredVolleys;
                evidence.clientSpreadReplicas = redShotgunSpread.replicas;
                evidence.clientSpreadUnmeasured = redShotgunSpread.unmeasuredVolleys;
                evidence.clientSpreadStepError = redShotgunSpread.maximumStepError;
                evidence.clientSpreadDrift = redShotgunSpread.maximumDrift;
                evidence.clientSpreadMinimumCentre = redShotgunSpread.minimumCentre;
                evidence.clientSpreadMaximumCentre = redShotgunSpread.maximumCentre;
                evidence.clientSpreadCentres = redShotgunSpread.centres;
                evidence.clientSpreadFailure = redShotgunSpread.failure;
            }
        }
        // g197: the pressure entry's load identity. It reuses the schedule field group the red
        // shotgun entry added (which stays null/zero for every other entry) and adds the load-level
        // pressure numbers plus the load-window frame distribution of the shared probe series.
        else if (BashelliskPressureMode)
        {
            evidence.waveMode = ProjectileCaseWavePlan.ModeScriptOverlap;
            evidence.scheduleClock = pressureClockType;
            evidence.waveSchedule = pressurePlan == null ? null : pressurePlan.Describe();
            evidence.requestedVolleys = pressurePlan == null ? 0 : pressurePlan.waves;
            evidence.volleyCount = pressureVolleys == null ? 0 : pressureVolleys.Count;
            evidence.volleysDispatched = pressureVolleys == null ? 0 : pressureVolleys.Count;
            evidence.volleySize = BashelliskPressurePlan.VolleySize;
            evidence.waveSpacingTicks = pressurePlan == null ? 0 : pressurePlan.spacingTicks;
            evidence.waveLifetimeTicks = pressurePlan == null ? 0 : pressurePlan.lifetimeTicks;
            evidence.scheduleFinalTick = pressureFinalTick;
            evidence.scheduleScriptTicksAtEnd = pressureScriptTicksAtEnd;
            evidence.scheduleTicksCoverLifetime = pressureTicksCoverLifetime;
            evidence.scheduleDrained = pressureDrained;
            evidence.scheduleInterrupted = pressureScheduleInterrupted;
            evidence.scheduleLoadSeconds = pressureLoadSeconds;
            evidence.scheduleFailure = pressureLoadFailure;
            evidence.scheduleLoadFirstFrame = pressureLoadFirstFrame;
            evidence.scheduleLoadLastFrame = pressureLoadLastFrame;
            evidence.pressureObservation = pressureObservation;
            evidence.peakAlive = pressurePeak;
            evidence.motionSampleStride = pressureMotionStride;
            evidence.overlapTransitions = pressureOverlapTransitions;
            evidence.loadFrames = pressureLoadFrames;
            evidence.loadFramesOver50 = pressureLoadOver50;
            evidence.loadFramesOver100 = pressureLoadOver100;
            evidence.loadP50Ms = pressureLoadP50;
            evidence.loadP95Ms = pressureLoadP95;
            evidence.loadP99Ms = pressureLoadP99;
            evidence.loadMaximumMs = pressureLoadMaximum;
        }
        evidence.arenaOwnership = "prototype+flow are allocated by the fixture arena helper and released by "
            + "ProjectileInstanceArena.Uninstall() from RealPlayProbe.Finish; no native asset is destroyed or "
            + "modified; this is not a product or Unity generation claim.";
        evidence.rows = instanceRows;
        evidence.drops = instanceDrops;
        evidence.failures = instanceFailures;
        List<ProjectileInstanceBullet> bullets = new List<ProjectileInstanceBullet>();
        for (int i = 0; i < instanceBullets.Count; i++)
        {
            ProjectileInstanceBullet bullet = new ProjectileInstanceBullet();
            bullet.ordinal = i;
            bullet.worldId = i < instanceWorldIds.Count ? (long)instanceWorldIds[i] : 0;
            bullet.initialTick = instanceInitialTick[i];
            bullet.firstTick = instanceFirstTick[i];
            bullet.lastTick = instanceLastTick[i];
            bullet.profileRows = instanceProfileRows[i];
            bullet.profileMismatches = instanceProfileMismatch[i];
            bullet.teleports = instanceTeleports[i];
            bullet.stalls = i < instanceStallFrames.Count ? instanceStallFrames[i] : 0;
            bullet.maximumStep = i < instanceMaximumStep.Count ? instanceMaximumStep[i] : 0f;
            bullet.reverseSegments = instanceReverseSegments[i];
            bullet.direction = instanceBullets[i] == null ? 0f : instanceBullets[i].Direction;
            bullet.excursion = instanceExcursion[i];
            bullet.clearance = instanceClearances[i];
            bullet.minimumSpeed = instanceMinimumSpeed[i] == float.MaxValue ? 0f : instanceMinimumSpeed[i];
            bullet.maximumSpeed = instanceMaximumSpeed[i] == float.MinValue ? 0f : instanceMaximumSpeed[i];
            bullet.end = instanceEnds[i];
            bullet.engineEnds = instanceEngineEnds[i];
            // 身份与初速来自生成瞬间的只读快照：Projectile 被销毁时不回读实体。
            bullet.prefab = i < instancePrefabNames.Count ? instancePrefabNames[i] : null;
            bullet.owner = i < instanceOwnerNames.Count ? instanceOwnerNames[i] : null;
            bullet.ownerName = i < instanceOwnerNames.Count ? instanceOwnerNames[i] : null;
            bullet.sprite = i < instanceSpriteNames.Count ? instanceSpriteNames[i] : null;
            bullet.components = i < instanceComponentNames.Count ? instanceComponentNames[i] : null;
            bullet.prefabSpeed = i < instanceBaseSpeed.Count ? instanceBaseSpeed[i] : 0f;
            bullet.prefabDamage = i < instanceBaseDamage.Count ? instanceBaseDamage[i] : 0f;
            bullet.prefabRange = i < instanceBaseRange.Count ? instanceBaseRange[i] : 0f;
            bullet.force = i < instanceBaseForce.Count ? instanceBaseForce[i] : 0f;
            bullet.rendererVisible = i < instanceRendererVisible.Count && instanceRendererVisible[i];
            bullet.initialSpeed = i < instanceInitialSpeed.Count ? instanceInitialSpeed[i] : 0f;
            bullet.initialDirection = i < instanceInitialDirection.Count ? instanceInitialDirection[i] : 0f;
            bullet.timeScale = instanceBankTimeScale;
            bullet.enemyBulletSpeedMultiplier = Projectile.EnemyBulletSpeedMultiplier;
            bullets.Add(bullet);
        }
        evidence.bullets = bullets.ToArray();
        List<ProjectileInstanceReplica> replicas = new List<ProjectileInstanceReplica>();
        for (int i = 0; i < instanceReplicaOrder.Count; i++)
        {
            uint id = instanceReplicaOrder[i];
            ProjectileInstanceReplica replica = new ProjectileInstanceReplica();
            replica.worldId = id;
            replica.firstFrame = instanceReplicaFirstFrame[id];
            replica.lastFrame = instanceReplicaLastFrame[id];
            replica.rows = instanceReplicaRows[id];
            replica.reversals = instanceReplicaReversals[id];
            replica.removed = instanceReplicaRemoved.Contains(id);
            replica.minimumAxis = instanceReplicaMinimumAxis[id] == float.MaxValue ? 0f : instanceReplicaMinimumAxis[id];
            replica.maximumAxis = instanceReplicaMaximumAxis[id] == float.MinValue ? 0f : instanceReplicaMaximumAxis[id];
            replicas.Add(replica);
        }
        evidence.replicas = replicas.ToArray();
        evidence.checks = instanceChecks.ToArray();
        // g197: the pressure entry really fires many original executions per run, so it publishes
        // its own boundary instead of borrowing the single-wave text; every other entry keeps the
        // accepted boundary exactly as it was.
        evidence.boundary = BashelliskPressureMode
            ? "Repeated original " + InstanceScriptType + " volleys, not one execution per run: role A re-initialises one real BulletScriptSource over the "
                + "source actor's own AIBulletBank, so every volley is a real original script execution under the real AttackBehaviors selector and its two "
                + "bullets are the bank's own objects with normal damage, collision and rendering; role B runs the stop-mod product path and only observes the "
                + "replicated bullets by their real world IDs. The fixture only stops its own source actor controllers and its own BulletScriptSource. The "
                + "volley schedule is counted in native BulletScript ticks read from a real scheduler script's Bullet.Tick (never a coroutine frame or a "
                + "wall-clock count) and its spacing is below the lifetime the non-spawning dry run of the configured original script measured, so consecutive "
                + "volleys really overlap; every bullet must end through the real script Vanish, and a real HitRigidbody/HitTile end is FAIL_ARENA. The motion "
                + "measurement writes per-bullet trajectory rows for a deterministic sample keyed by the real world ID (worldId % stride == 0, the same key on "
                + "both peers) whose stride is derived from the measured lifetime and a fixed row budget; the host writes at most one row per native tick per "
                + "sampled bullet and the client stops admitting new sampled replicas at half of its bounded row series, so it is not a complete per-bullet "
                + "trajectory record of the whole load; the performance measurement writes no per-bullet "
                + "trajectory rows and no per-bullet resource identity at all and reuses the shared per-frame probe series, whose load window is delimited by the "
                + "dispatch loop's own frames. Root IsEnded is recorded but never used as script completion. This observation is not a performance qualification, "
                + "does not close issue #33 by itself and does not claim the load is smooth."
            : RedShotgunMode
            ? "Repeated original " + InstanceScriptType + " five-shot volleys, not one execution per run: role A re-initialises one real "
                + "BulletScriptSource over the source actor's own AIBulletBank, so every volley is a real original five-bullet execution "
                + "(-12/-6/0/+6/+12 relative to the aim angle at fire time, absolute speed 5) under the real AttackBehaviors selector, with normal "
                + "damage, collision and rendering; role B runs the stop-mod product path and only observes the replicated bullets by their real world "
                + "IDs. The fixture only stops its own source actor controllers and its own BulletScriptSource. The script-overlap schedule fires the "
                + "plan's own 64 volleys (320 bullets) on a native BulletScript tick clock read from a real scheduler script's Bullet.Tick, with a "
                + "6-tick spacing below the 180-tick lifetime the non-spawning dry run measured, so consecutive volleys really overlap; the run "
                + "publishes planned, requested and dispatched volley counts side by side. These bullets fly into the arena's real walls, so an end "
                + "event is either the original script Vanish or a real HitRigidbody/HitTile collision; the entry's own check requires EVERY bullet "
                + "to reach one of those two real ends, and a bullet with no real end event fails the run. The motion measurement writes per-frame "
                + "trajectory rows; the performance measurement writes none and reuses the shared per-frame probe series, whose load window is "
                + "delimited by the dispatch loop's own frames. Root IsEnded is recorded but never used as script completion. This observation is "
                + "not a performance qualification and does not close issue #36 by itself."
            : "One original " + InstanceScriptType + " execution per run, not per peer: role A fires it through the real AIActor bank and "
            + "the real AttackBehaviors selector and observes the native projectile objects with normal damage, collision and rendering; role B runs the "
            + "stop-mod product path and only observes the replicated bullets by their real world IDs. The fixture only stops its own source actor "
            + "controllers and its own BulletScriptSource. The requirement comes from a non-spawning dry run of the configured original script instance; "
            + "it is an arena geometry bound, not an accepted pass threshold. When the launch requests it, the measurement room is the empty prototype this "
            + "fixture gave the native generator as the floor's entrance room: the prototype identity and layout index are reported per end and a room that "
            + "is not that prototype fails the run instead of falling back to a natural room. Root IsEnded is recorded but never used as script completion. "
            + "Collision-free completion is required: a real HitRigidbody/HitTile end is FAIL_ARENA. This observation is not a performance qualification and "
            + "does not close the issue by itself.";
        fsData serialized;
        new fsSerializer().TrySerialize(evidence, out serialized).AssertSuccess();
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(serialized));
    }
}
