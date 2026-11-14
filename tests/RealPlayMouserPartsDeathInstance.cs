// #205 native fixture: Mouser's death branch produces shardClusters debris through the original
// SpawnShardsOnDeath -> ShardCluster.SpawnShards chain. The fixture proves the additive 0x1B channel
// end to end on two real peers:
//   * Role A (authority) discovers the prefab from the live EnemyDatabase by the ticket GUID
//     (be0683affb0e41bbb699cb7125fdded6), spawns it through AIActor.Spawn and only drives the
//     native lethal HealthHaver.ApplyDamage path; it reads the live prefab scan (helmet/child
//     counts, shard cluster bounds) and records every shard the original chain produced.
//   * Role B (client) never drives a local script; it scans its own StaticReferenceManager.AllDebris
//     for the same prefab shard names and records first-seen frame/UTC/visibility/position.
// Rows join on the shared machine wall clock; the wrapper compares per-round counts and the
// 500 ms / 30-frame window against the product's own counters (0x1B receive/replay).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using Dungeonator;
using EtgMultiplayer;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string MouserPartsDeathInstanceId = "mouser-parts-death";
    private const string MouserPartsDeathTestId = "enemy-presentation-discovery:mouser-parts-death";
    private const string MouserPartsDeathProjectileId = "PRJ-ENEMY-PRESENTATION-MOUSER-PARTS-DEATH";
    private const string MouserGuid = "be0683affb0e41bbb699cb7125fdded6";
    private const int MouserPartsDeathIssue = 205;
    private const float MouserRoundSettleSeconds = 2.5f;
    private const float MouserCaptureLandSeconds = 3f;
    private const int MouserMaxRows = 4000;

    private bool MouserPartsDeathMode { get { return projectileInstanceId == MouserPartsDeathInstanceId; } }

    private readonly List<Dictionary<string, object>> mouserChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> mouserRounds = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> mouserShardRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> mouserCaptures = new List<Dictionary<string, object>>();
    private readonly List<string> mouserUnobserved = new List<string>();
    private readonly List<string> mouserEvidenceNotes = new List<string>();
    private readonly List<string> mouserShardNames = new List<string>();
    private readonly HashSet<int> mouserSeenShards = new HashSet<int>();
    private readonly HashSet<int> mouserRoundSeen = new HashSet<int>();
    private AIActor mouserPrefab;
    private AIActor mouserActor;
    private string mouserEntryName;
    private string mouserPrefabName;
    private string mouserSeed;
    private string mouserMeasurement = "Motion";
    private Dictionary<string, object> mouserPrefabRow;
    private bool mouserRunning;
    private bool mouserValidated;
    private bool mouserPassed;
    private bool mouserHarnessFailed;
    private string mouserHarnessReason;
    private float mouserRequestedSeconds = 30f;
    private long mouserObservedFrames;
    private int mouserCurrentRound = -1;
    private int mouserSpawnedCount;
    private int mouserDeadCount;
    private long mouserSpawnWallMs;
    private long mouserFirstShardWallMs;

    private static readonly DateTime MouserWallEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private void InstallMouserPartsDeathDiagnostics(Harmony observation)
    {
        if (!MouserPartsDeathMode) return;
        Log("MOUSER-PARTS INSTALL issue=" + MouserPartsDeathIssue
            + " instance=" + MouserPartsDeathInstanceId + " hook=none(observed-only)");
    }

    private void ObserveMouserPartsDeathFrame()
    {
        if (!MouserPartsDeathMode || !mouserRunning) return;
        mouserObservedFrames++;
        MouserScanShards();
    }

    private static long MouserWallMs()
    {
        return (long)(DateTime.UtcNow - MouserWallEpoch).TotalMilliseconds;
    }

    private void MouserCheck(string group, bool passed, string name)
    {
        mouserChecks.Add(ChancebulonObject("group", group, "passed", passed, "name", name));
        Log("MOUSER-PARTS CHECK " + (passed ? "PASS" : "FAIL") + " [" + group + "] " + name);
    }

    private void MouserHarnessFailure(string reason)
    {
        if (mouserHarnessFailed) return;
        mouserHarnessFailed = true;
        mouserHarnessReason = reason;
        Log("MOUSER-PARTS HARNESS-FAIL " + reason);
    }

    private static string MouserF(float value)
    {
        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private bool MouserDiscover(out string problem)
    {
        problem = null;
        mouserPrefab = null;
        mouserShardNames.Clear();
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> matches = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            string guid = null;
            try { guid = entry.myGuid; } catch (Exception) { guid = null; }
            AIActor prefab = null;
            try { prefab = entry.GetPrefab<AIActor>(); } catch (Exception) { prefab = null; }
            string prefabGuid = prefab == null ? null : prefab.EnemyGuid;
            bool guidMatch = String.Equals(guid, MouserGuid, StringComparison.OrdinalIgnoreCase)
                || String.Equals(prefabGuid, MouserGuid, StringComparison.OrdinalIgnoreCase);
            if (!guidMatch || prefab == null) continue;
            matches.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        if (matches.Count == 0)
        {
            problem = "no EnemyDatabase entry carries the #205 Mouser GUID " + MouserGuid;
            return false;
        }
        matches.Sort(delegate(KeyValuePair<string, AIActor> left, KeyValuePair<string, AIActor> right)
        {
            return String.CompareOrdinal(left.Key, right.Key);
        });
        mouserEntryName = matches[0].Key;
        mouserPrefab = matches[0].Value;
        mouserPrefabName = mouserPrefab.name;
        SpawnShardsOnDeath shards = mouserPrefab.GetComponent<SpawnShardsOnDeath>();
        if (shards == null || shards.shardClusters == null || shards.shardClusters.Length == 0)
        {
            problem = "the Mouser prefab carries no SpawnShardsOnDeath shard cluster.";
            return false;
        }
        for (int c = 0; c < shards.shardClusters.Length; c++)
        {
            ShardCluster cluster = shards.shardClusters[c];
            if (cluster == null || cluster.clusterObjects == null) continue;
            for (int o = 0; o < cluster.clusterObjects.Length; o++)
            {
                DebrisObject prefab = cluster.clusterObjects[o];
                if (prefab != null && prefab.gameObject != null && !mouserShardNames.Contains(prefab.gameObject.name))
                    mouserShardNames.Add(prefab.gameObject.name);
            }
        }
        return mouserShardNames.Count > 0;
    }

    private Dictionary<string, object> MouserReadPrefabScan(AIActor prefab)
    {
        List<string> components = new List<string>();
        int helmetCount = 0;
        if (prefab != null)
        {
            Component[] all = prefab.GetComponents<Component>();
            if (all != null)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] == null) continue;
                    string name = all[i].GetType().Name;
                    components.Add(name);
                    if (String.Equals(name, "HelmetController", StringComparison.Ordinal)) helmetCount++;
                }
            }
        }
        int childCount = prefab == null || prefab.transform == null ? -1 : prefab.transform.childCount;
        SpawnShardsOnDeath shards = prefab == null ? null : prefab.GetComponent<SpawnShardsOnDeath>();
        int clusterCount = -1;
        int minFrom = -1;
        int maxFrom = -1;
        int objectCount = -1;
        bool shardAnimator = false;
        bool playOnTrigger = false;
        List<string> shardNames = new List<string>();
        List<string> clusterNotes = new List<string>();
        if (shards != null && shards.shardClusters != null)
        {
            clusterCount = shards.shardClusters.Length;
            for (int c = 0; c < shards.shardClusters.Length; c++)
            {
                ShardCluster cluster = shards.shardClusters[c];
                if (cluster == null) continue;
                if (c == 0) { minFrom = cluster.minFromCluster; maxFrom = cluster.maxFromCluster; }
                if (cluster.clusterObjects == null) continue;
                if (c == 0) objectCount = cluster.clusterObjects.Length;
                for (int o = 0; o < cluster.clusterObjects.Length; o++)
                {
                    DebrisObject shardTemplate = cluster.clusterObjects[o];
                    if (shardTemplate == null || shardTemplate.gameObject == null) continue;
                    shardNames.Add(shardTemplate.gameObject.name);
                    clusterNotes.Add("cluster" + c + "/object" + o + "=" + shardTemplate.gameObject.name
                        + ",playAnimationOnTrigger=" + shardTemplate.playAnimationOnTrigger);
                    if (shardTemplate.playAnimationOnTrigger) playOnTrigger = true;
                    if (shardTemplate.GetComponent<tk2dSpriteAnimator>() != null) shardAnimator = true;
                }
            }
        }
        return ChancebulonObject(
            "guid", MouserGuid, "prefabName", prefab == null ? null : prefab.name,
            "entryName", mouserEntryName,
            "helmetControllerCount", helmetCount,
            "childGameObjectCount", childCount,
            "spawnShardsOnDeath", shards != null,
            "components", components,
            "shardClustersLength", clusterCount,
            "minFromCluster", minFrom, "maxFromCluster", maxFrom,
            "clusterObjectsLength", objectCount,
            "shardNames", shardNames, "clusterNotes", clusterNotes,
            "shardAnimatorPresent", shardAnimator, "shardPlayAnimationOnTrigger", playOnTrigger,
            "helmetNote", "D1: Mouser prefab carries no HelmetController and no bound child object; "
                + "the helmet half is N/A-with-proof by this live-prefab scan, not a new closing condition.");
    }

    private static System.Reflection.FieldInfo mouserFirstFrameField;

    // 只读证据：HealthHaver.isFirstFrame 是 private 字段（decompiled/HealthHaver.cs:212），
    // 驱动只读取并发布，不修改它；致死仍只经原生 ApplyDamage。
    private static bool MouserIsFirstFrame(HealthHaver health)
    {
        try
        {
            if (mouserFirstFrameField == null)
                mouserFirstFrameField = AccessTools.Field(typeof(HealthHaver), "isFirstFrame");
            if (mouserFirstFrameField == null) return false;
            return (bool)mouserFirstFrameField.GetValue(health);
        }
        catch (Exception) { return false; }
    }

    private void MouserScanShards()
    {
        if (mouserShardNames.Count == 0) return;
        List<DebrisObject> all = StaticReferenceManager.AllDebris;
        if (all == null) return;
        for (int i = 0; i < all.Count; i++)
        {
            DebrisObject debris = all[i];
            if (debris == null || debris.gameObject == null) continue;
            string name = debris.gameObject.name;
            bool matched = false;
            for (int n = 0; n < mouserShardNames.Count; n++)
            {
                if (name.IndexOf(mouserShardNames[n], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    matched = true;
                    break;
                }
            }
            if (!matched) continue;
            int instance = debris.gameObject.GetInstanceID();
            if (!mouserSeenShards.Add(instance)) continue;
            if (mouserShardRows.Count >= MouserMaxRows)
            {
                mouserShardRows.RemoveRange(0, MouserMaxRows / 4);
                mouserSeenShards.Clear();
                for (int r = 0; r < mouserShardRows.Count; r++)
                {
                    object id = mouserShardRows[r]["instanceId"];
                    if (id is int) mouserSeenShards.Add((int)id);
                }
            }
            Renderer renderer = null;
            try { renderer = debris.GetComponent<Renderer>(); } catch (Exception) { renderer = null; }
            bool visible = renderer != null && renderer.enabled && debris.gameObject.activeInHierarchy;
            bool inView = false;
            Camera camera = Camera.main;
            if (camera != null)
            {
                Vector3 viewport = camera.WorldToViewportPoint(debris.transform.position);
                inView = viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
                    && viewport.y >= 0f && viewport.y <= 1f;
            }
            mouserShardRows.Add(ChancebulonObject(
                "role", role, "round", mouserCurrentRound,
                "instanceId", instance, "name", name,
                "wallMs", MouserWallMs(), "frame", Time.frameCount,
                "x", MouserF(debris.transform.position.x),
                "y", MouserF(debris.transform.position.y),
                "renderer", renderer != null, "rendererEnabled", renderer != null && renderer.enabled,
                "visible", visible, "cameraInViewport", inView));
            if (mouserCurrentRound >= 0 && mouserFirstShardWallMs <= 0)
                mouserFirstShardWallMs = MouserWallMs();
            if (mouserCurrentRound >= 0) mouserRoundSeen.Add(instance);
        }
    }

    private IEnumerator MouserCapture(string label)
    {
        string name = "mouser-parts-death-" + role + "-" + label + ".png";
        string path = Path.Combine(output, name);
        float requestedSeconds = Time.realtimeSinceStartup;
        CaptureProbeScreenshot(path);
        yield return WaitForPhotoFrame("mouser-parts-death " + label);
        float deadline = requestedSeconds + MouserCaptureLandSeconds;
        long bytes = -1;
        int polls = 0;
        while (Time.realtimeSinceStartup < deadline)
        {
            polls++;
            try
            {
                if (File.Exists(path))
                {
                    long length = new FileInfo(path).Length;
                    if (length > 0) { bytes = length; break; }
                }
            }
            catch (Exception) { }
            yield return null;
        }
        mouserCaptures.Add(ChancebulonObject("label", label, "file", name, "bytes", bytes,
            "landTimeoutSeconds", MouserCaptureLandSeconds, "pollFrames", polls));
        Log("MOUSER-PARTS CAPTURE " + label + " bytes=" + bytes.ToString(CultureInfo.InvariantCulture));
    }

    private IEnumerator MouserPartsDeathChecks()
    {
        IEnumerator run = MouserPartsDeathRun();
        while (true)
        {
            object current = null;
            bool moved;
            try
            {
                moved = run.MoveNext();
                if (moved) current = run.Current;
            }
            catch (Exception error)
            {
                MouserHarnessFailure("fixture exception: " + error.GetType().Name + ": " + error.Message);
                Log("MOUSER-PARTS EXCEPTION " + error);
                break;
            }
            if (!moved) break;
            yield return current;
        }
        IDisposable disposable = run as IDisposable;
        if (disposable != null) { try { disposable.Dispose(); } catch (Exception) { } }
        MouserPartsDeathFinish();
    }

    private IEnumerator MouserPartsDeathRun()
    {
        projectileInstanceIssue = MouserPartsDeathIssue;
        mouserSeed = Arg("-etgm-real-seed");
        string secondsArg = Arg("-etgm-projectile-seconds");
        float parsedSeconds;
        if (secondsArg != null && float.TryParse(secondsArg, NumberStyles.Float,
            CultureInfo.InvariantCulture, out parsedSeconds) && parsedSeconds > 0f)
            mouserRequestedSeconds = Mathf.Clamp(parsedSeconds, 10f, 90f);
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null || player.CurrentRoom == null)
        {
            MouserHarnessFailure("no native current player/room");
            yield break;
        }
        RoomHandler room = player.CurrentRoom;
        string measurementArg = Arg("-etgm-projectile-observation");
        mouserMeasurement = "Motion";
        if (measurementArg != null && !String.Equals(measurementArg, "Motion", StringComparison.OrdinalIgnoreCase))
            MouserHarnessFailure("only the Motion axis is admitted for #205 (got " + measurementArg + ")");
        instanceArenaRequested = ProjectileInstanceArena.Enabled;
        if (instanceArenaRequested)
        {
            string arenaProblem;
            int roomIndex;
            int prototypeIndex;
            instanceArenaIdentityOk = ProjectileInstanceArena.Validate(room, out arenaProblem,
                out roomIndex, out prototypeIndex);
            instanceArenaRoomIndex = roomIndex;
            instanceArenaPrototypeIndex = prototypeIndex;
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            ProjectileInstanceArena.CountGeneratedCells(room, out instanceArenaOpenCells,
                out instanceArenaTotalCells);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            Log("MOUSER-PARTS ARENA " + (instanceArenaIdentity ?? "<none>")
                + " identity=" + (instanceArenaIdentityOk ? 1 : 0)
                + " entrance=" + (instanceArenaEntrance ? 1 : 0));
            if (!instanceArenaIdentityOk)
                MouserHarnessFailure("fixture arena identity: " + (arenaProblem ?? "unknown"));
            if (!instanceArenaEntrance)
                MouserHarnessFailure("fixture arena is not the generated entrance room");
        }
        else MouserHarnessFailure("ProjectileInstanceArena is required for #205");
        RequestFixtureHealth();
        yield return Wait("mouser-parts session", delegate { return CoalSessionReady(); },
            mouserRequestedSeconds + 30f, delegate
            {
                return "sessionStarted=" + Field<bool>("sessionStarted")
                    + " peers=" + CoalPeers() + "/" + CoalExpectedRemotePeers();
            });
        Log("MOUSER-PARTS SESSION-READY role=" + role + " seed=" + (mouserSeed ?? "<none>"));
        string problem;
        if (!MouserDiscover(out problem))
        {
            MouserHarnessFailure("Mouser discovery: " + problem);
            yield break;
        }
        mouserPrefabRow = MouserReadPrefabScan(mouserPrefab);
        Log("MOUSER-PARTS DISCOVER entry=" + mouserEntryName + " prefab=" + mouserPrefabName
            + " shards=" + String.Join(",", mouserShardNames.ToArray()));
        mouserRunning = true;
        float windowStart = Time.realtimeSinceStartup;
        try
        {
            if (String.Equals(role, "A", StringComparison.Ordinal))
            {
                Vector2 center = room.area.UnitCenter;
                for (int roundIndex = 0; roundIndex < 3; roundIndex++)
                {
                    mouserCurrentRound = roundIndex;
                    mouserRoundSeen.Clear();
                    mouserFirstShardWallMs = 0;
                    long roundStart = MouserWallMs();
                    long roundSpawnWall = 0;
                    long roundDeathWall = 0;
                    bool spawned = false;
                    bool dead = false;
                    int framesWaited = 0;
                    float healthBefore = -1f;
                    float healthAfter = -1f;
                    bool isVulnerableBefore = false;
                    bool preventAllDamageBefore = false;
                    bool isFirstFrameBefore = false;
                    bool clearedVulnerable = false;
                    bool clearedPreventAllDamage = false;
                    bool damageApplied = false;
                    bool deadAfterDamage = false;
                    bool damageReducedHealth = false;
                    int damageAttempts = 0;
                    Vector2 point = new Vector2(center.x + 2f + roundIndex * 1.5f, center.y);
                    try
                    {
                        mouserActor = AIActor.Spawn(mouserPrefab, point, room, false,
                            AIActor.AwakenAnimationType.Default, true);
                        mouserSpawnWallMs = MouserWallMs();
                        roundSpawnWall = mouserSpawnWallMs;
                        spawned = mouserActor != null;
                    }
                    catch (Exception error)
                    {
                        MouserHarnessFailure("AIActor.Spawn threw " + error.GetType().Name);
                    }
                    if (spawned)
                    {
                        mouserSpawnedCount++;
                        try
                        {
                            if (!mouserActor.HasBeenEngaged) mouserActor.HasBeenEngaged = true;
                            if (mouserActor.behaviorSpeculator != null) mouserActor.behaviorSpeculator.enabled = false;
                            if (mouserActor.aiShooter != null) mouserActor.aiShooter.enabled = false;
                            mouserActor.PlayerTarget = player;
                        }
                        catch (Exception) { }
                        float registerUntil = Time.realtimeSinceStartup + 6f;
                        int key;
                        while (Time.realtimeSinceStartup < registerUntil && CoalFindState(mouserActor, out key) == null)
                        {
                            framesWaited++;
                            yield return null;
                        }
                        // momus-203 r1 修窗：至少等一帧，让 HealthHaver.Update() 把私有 isFirstFrame 清成
                        // false（decompiled/HealthHaver.cs:442 与 :608）；否则同帧 ApplyDamage 被首帧门吞掉。
                        framesWaited++;
                        yield return null;
                        if (mouserActor.healthHaver != null)
                        {
                            HealthHaver hh = mouserActor.healthHaver;
                            healthBefore = hh.GetCurrentHealth();
                            try { isVulnerableBefore = hh.IsVulnerable; } catch (Exception) { }
                            try { preventAllDamageBefore = hh.PreventAllDamage; } catch (Exception) { }
                            isFirstFrameBefore = MouserIsFirstFrame(hh);
                            if (!isVulnerableBefore)
                            {
                                try { hh.IsVulnerable = true; } catch (Exception) { }
                                clearedVulnerable = true;
                            }
                            if (preventAllDamageBefore)
                            {
                                try { hh.PreventAllDamage = false; } catch (Exception) { }
                                clearedPreventAllDamage = true;
                            }
                            try
                            {
                                hh.ApplyDamage(1000000f, Vector2.up, "etgm-t205-fatal",
                                    CoreDamageTypes.None, DamageCategory.Unstoppable, true);
                                damageApplied = true;
                                damageAttempts = 1;
                                roundDeathWall = MouserWallMs();
                                healthAfter = hh.GetCurrentHealth();
                                deadAfterDamage = hh.IsDead;
                                damageReducedHealth = healthAfter < healthBefore;
                            }
                            catch (Exception error)
                            {
                                MouserHarnessFailure("native lethal ApplyDamage threw " + error.GetType().Name);
                            }
                        }
                        else MouserHarnessFailure("spawned Mouser has no HealthHaver");
                        float settle = Time.realtimeSinceStartup + MouserRoundSettleSeconds;
                        while (Time.realtimeSinceStartup < settle)
                        {
                            if (mouserActor != null && mouserActor.healthHaver != null)
                            {
                                if (mouserActor.healthHaver.IsDead) dead = true;
                                healthAfter = mouserActor.healthHaver.GetCurrentHealth();
                            }
                            MouserScanShards();
                            yield return null;
                        }
                        if (!damageApplied)
                        {
                            // 已由上面的 harness failure 记录；这里不再冒充死亡。
                        }
                        else if (!damageReducedHealth && healthAfter >= healthBefore)
                        {
                            MouserHarnessFailure("native lethal ApplyDamage did not reduce Mouser health in round "
                                + roundIndex + " (before=" + healthBefore.ToString("0.###", CultureInfo.InvariantCulture)
                                + " after=" + healthAfter.ToString("0.###", CultureInfo.InvariantCulture)
                                + " isVulnerable=" + isVulnerableBefore + " preventAllDamage=" + preventAllDamageBefore
                                + " isFirstFrame=" + isFirstFrameBefore + " framesWaited=" + framesWaited
                                + "); stop with evidence, no retry, no product claim");
                        }
                        else if (!dead)
                        {
                            MouserHarnessFailure("native lethal ApplyDamage reduced but did not kill Mouser in round "
                                + roundIndex + " (before=" + healthBefore.ToString("0.###", CultureInfo.InvariantCulture)
                                + " after=" + healthAfter.ToString("0.###", CultureInfo.InvariantCulture)
                                + " attempts=" + damageAttempts + ")");
                        }
                        if (dead) mouserDeadCount++;
                    }
                    int count = mouserRoundSeen.Count;
                    mouserRounds.Add(ChancebulonObject(
                        "round", roundIndex, "startWallMs", roundStart,
                        "spawnWallMs", roundSpawnWall, "deathWallMs", roundDeathWall,
                        "spawned", spawned, "deathObserved", dead,
                        "framesWaited", framesWaited,
                        "healthBefore", healthBefore, "healthAfter", healthAfter,
                        "isVulnerableBefore", isVulnerableBefore,
                        "preventAllDamageBefore", preventAllDamageBefore,
                        "isFirstFrameBefore", isFirstFrameBefore,
                        "clearedVulnerable", clearedVulnerable,
                        "clearedPreventAllDamage", clearedPreventAllDamage,
                        "damageAttempts", damageAttempts,
                        "damageApplied", damageApplied, "deadAfterDamage", deadAfterDamage,
                        "damageReducedHealth", damageReducedHealth,
                        "shardCount", count,
                        "firstShardWallMs", mouserFirstShardWallMs,
                        "shardNames", MouserRoundShardNames()));
                    Log("MOUSER-PARTS ROUND " + roundIndex + " spawned=" + (spawned ? 1 : 0)
                        + " dead=" + (dead ? 1 : 0) + " shards=" + count.ToString(CultureInfo.InvariantCulture));
                    if (mouserActor != null && mouserActor.gameObject != null)
                    {
                        try { UnityEngine.Object.Destroy(mouserActor.gameObject); } catch (Exception) { }
                        mouserActor = null;
                    }
                }
                yield return MouserCapture("window");
            }
            else
            {
                yield return MouserCapture("window");
            }
            while (Time.realtimeSinceStartup - windowStart < mouserRequestedSeconds)
            {
                MouserScanShards();
                yield return null;
            }
        }
        finally
        {
            mouserCurrentRound = -1;
        }
    }

    private List<string> MouserRoundShardNames()
    {
        List<string> names = new List<string>();
        for (int i = 0; i < mouserShardRows.Count; i++)
        {
            if (Convert.ToInt32(mouserShardRows[i]["round"], CultureInfo.InvariantCulture) != mouserCurrentRound) continue;
            string name = Convert.ToString(mouserShardRows[i]["name"], CultureInfo.InvariantCulture);
            if (!names.Contains(name)) names.Add(name);
        }
        return names;
    }

    private void MouserPartsDeathFinish()
    {
        mouserRunning = false;
        MouserPartsDeathChecksCore();
        MouserPartsDeathWriteEvidence();
        if (mouserActor != null && mouserActor.gameObject != null)
        {
            try { UnityEngine.Object.Destroy(mouserActor.gameObject); } catch (Exception) { }
            mouserActor = null;
        }
    }

    private long MouserCounter(bool host, bool sent, bool received, bool replays, bool missing,
        bool dropped, bool invalid)
    {
        try
        {
            if (host) return EtgMultiplayerPlugin.ShardFxBurstsCaptured;
            if (sent) return EtgMultiplayerPlugin.ShardFxRecordsSent;
            if (received) return EtgMultiplayerPlugin.ShardFxRecordsReceived;
            if (replays) return EtgMultiplayerPlugin.ShardFxReplays;
            if (missing) return EtgMultiplayerPlugin.ShardFxReplayMissing;
            if (dropped) return EtgMultiplayerPlugin.ShardFxDropped;
            return EtgMultiplayerPlugin.ShardFxInvalid;
        }
        catch (Exception) { return -1; }
    }

    private void MouserPartsDeathChecksCore()
    {
        bool isA = String.Equals(role, "A", StringComparison.Ordinal);
        bool anyVisible = false;
        for (int i = 0; i < mouserShardRows.Count; i++)
            if (Convert.ToBoolean(mouserShardRows[i]["visible"], CultureInfo.InvariantCulture)) anyVisible = true;
        bool anyCapture = false;
        for (int i = 0; i < mouserCaptures.Count; i++)
            if (Convert.ToInt64(mouserCaptures[i]["bytes"], CultureInfo.InvariantCulture) > 0) anyCapture = true;
        if (isA)
        {
            MouserCheck("objectExists", mouserPrefab != null, "the live EnemyDatabase carries the #205 Mouser GUID");
            MouserCheck("objectExists", mouserSpawnedCount == 3, "three original prefab spawns through AIActor.Spawn");
            MouserCheck("objectExists", mouserDeadCount == 3, "all three spawns died through native HealthHaver.ApplyDamage");
            MouserCheck("objectExists", mouserPrefabRow != null
                && Convert.ToInt32(mouserPrefabRow["helmetControllerCount"], CultureInfo.InvariantCulture) == 0,
                "D1: the live prefab scan finds no HelmetController (helmet half is N/A-with-proof)");
            MouserCheck("objectExists", mouserPrefabRow != null
                && Convert.ToInt32(mouserPrefabRow["childGameObjectCount"], CultureInfo.InvariantCulture) == 0,
                "D1: the live prefab scan finds no bound child GameObject");
            MouserCheck("objectExists", mouserPrefabRow != null
                && Convert.ToBoolean(mouserPrefabRow["spawnShardsOnDeath"], CultureInfo.InvariantCulture),
                "the live prefab carries SpawnShardsOnDeath");
            MouserCheck("objectExists", mouserPrefabRow != null
                && Convert.ToInt32(mouserPrefabRow["shardClustersLength"], CultureInfo.InvariantCulture) == 1,
                "the ticket resource card has exactly one shard cluster");
            MouserCheck("objectExists", mouserPrefabRow != null
                && Convert.ToInt32(mouserPrefabRow["minFromCluster"], CultureInfo.InvariantCulture) == 1
                && Convert.ToInt32(mouserPrefabRow["maxFromCluster"], CultureInfo.InvariantCulture) == 2,
                "the ticket resource card bounds are minFromCluster=1 / maxFromCluster=2");
            MouserCheck("childPhase", mouserRounds.Count == 3, "three death rounds were driven");
            bool countOk = true;
            for (int i = 0; i < mouserRounds.Count; i++)
            {
                int count = Convert.ToInt32(mouserRounds[i]["shardCount"], CultureInfo.InvariantCulture);
                if (count < 1 || count > 2) countOk = false;
            }
            MouserCheck("childPhase", countOk, "every death produced 1..2 shards inside the resource-card bounds");
            MouserCheck("childPhase", MouserCounter(true, false, false, false, false, false, false) >= 3,
                "the product captured at least one 0x1B record per death (>=3)");
            MouserCheck("childPhase", MouserCounter(false, true, false, false, false, false, false) >= 1,
                "the product sent at least one 0x1B datagram");
            MouserCheck("childPhase", !mouserHarnessFailed, "no fixture-integrity failure on the authority");
        }
        else
        {
            MouserCheck("objectExists", mouserPrefab != null, "the client resolves the same Mouser prefab by GUID");
            MouserCheck("objectExists", mouserShardRows.Count > 0,
                "the client saw at least one replayed shard debris object");
            MouserCheck("childPhase", MouserCounter(false, false, true, false, false, false, false) > 0,
                "the client received 0x1B shard records");
            MouserCheck("childPhase", MouserCounter(false, false, false, true, false, false, false)
                == MouserCounter(false, false, true, false, false, false, false),
                "every received record was replayed through the native debris path");
            MouserCheck("childPhase", MouserCounter(false, false, false, false, true, false, false) == 0,
                "no replay was missing its prefab/cluster/object");
            MouserCheck("childPhase", MouserCounter(false, false, false, false, false, true, false) == 0,
                "no shard record was dropped");
            MouserCheck("childPhase", MouserCounter(false, false, false, false, false, false, true) == 0,
                "no shard datagram failed validation");
            MouserCheck("childPhase", anyVisible, "at least one replayed shard was visible");
            MouserCheck("childPhase", EtgMultiplayerPlugin.ShardFxReplayFrameMax <= 30,
                "receive-to-scene delay is within the 30-frame rule");
            MouserCheck("childPhase", !mouserHarnessFailed, "no fixture-integrity failure on the client");
        }
        MouserCheck("peersSync", mouserShardRows.Count > 0, "shard rows were recorded on this peer");
        MouserCheck("peersSync", Field<bool>("sessionStarted"), "the session stayed started through the window");
        MouserCheck("peersSync", mouserObservedFrames > 0, "the observation window rendered frames");
        MouserCheck("peersSync", anyCapture, "a real screenshot landed on disk");
        bool all = !mouserHarnessFailed;
        for (int i = 0; i < mouserChecks.Count; i++)
            if (!Convert.ToBoolean(mouserChecks[i]["passed"], CultureInfo.InvariantCulture)) all = false;
        mouserValidated = true;
        mouserPassed = all;
        if (!all) mouserUnobserved.Add("one or more fixture-integrity checks failed; see checks[]");
        if (!String.Equals(role, "A", StringComparison.Ordinal))
            mouserEvidenceNotes.Add("client rows are local first-seen observations; the client never drives "
                + "a local script, AI or damage (localScriptDriven=false).");
    }

    private Dictionary<string, object> MouserCountersRow()
    {
        return ChancebulonObject(
            "captured", MouserCounter(true, false, false, false, false, false, false),
            "sent", MouserCounter(false, true, false, false, false, false, false),
            "received", MouserCounter(false, false, true, false, false, false, false),
            "replays", MouserCounter(false, false, false, true, false, false, false),
            "missing", MouserCounter(false, false, false, false, true, false, false),
            "dropped", MouserCounter(false, false, false, false, false, true, false),
            "invalid", MouserCounter(false, false, false, false, false, false, true),
            "replayFrameMax", EtgMultiplayerPlugin.ShardFxReplayFrameMax);
    }

    private Dictionary<string, object> MouserConclusion(string group, string note)
    {
        List<Dictionary<string, object>> mapped = new List<Dictionary<string, object>>();
        bool all = true;
        for (int i = 0; i < mouserChecks.Count; i++)
        {
            if (!String.Equals(Convert.ToString(mouserChecks[i]["group"], CultureInfo.InvariantCulture),
                group, StringComparison.Ordinal)) continue;
            mapped.Add(mouserChecks[i]);
            if (!Convert.ToBoolean(mouserChecks[i]["passed"], CultureInfo.InvariantCulture)) all = false;
        }
        if (mapped.Count == 0) all = false;
        return ChancebulonObject("passed", all, "checks", mapped, "note", note);
    }

    private void MouserPartsDeathWriteEvidence()
    {
        Dictionary<string, object> conclusions = new Dictionary<string, object>();
        conclusions.Add("objectExists", MouserConclusion("objectExists",
            "ticket GUID discovered from the live EnemyDatabase; the authority spawned the real prefab and the client resolves the same prefab"));
        conclusions.Add("childPhase", MouserConclusion("childPhase",
            "the original SpawnShardsOnDeath chain produced shards on A and the product replayed them on B; the helmet half is N/A-with-proof"));
        conclusions.Add("peersSync", MouserConclusion("peersSync",
            "A/B first-seen rows join on the shared machine wall clock; product counters prove the 0x1B receive/replay path"));
        bool isA = String.Equals(role, "A", StringComparison.Ordinal);
        Dictionary<string, object> evidence = ChancebulonObject(
            "schema", 1, "issue", MouserPartsDeathIssue, "instanceId", MouserPartsDeathInstanceId,
            "testId", MouserPartsDeathTestId, "projectileId", MouserPartsDeathProjectileId, "role", role,
            "measurement", mouserMeasurement, "seed", mouserSeed,
            "measuredRevision", (int)WireProtocol.Revision,
            "recordSize", EtgMultiplayerPlugin.ShardFxRecordSize,
            "maxRecords", EtgMultiplayerPlugin.ShardFxRecordMax,
            "headerSize", EtgMultiplayerPlugin.ShardFxHeaderSize,
            "recordLayoutNote", "0x1B record 28B: id u16@0|cluster u8@2|object u8@3|forceX i16@4|forceY i16@6|"
                + "spawnX i16@8|spawnY i16@10|hostFrame u32@12|hostUtcMs u32@16|forceZ i16@20|height u16@22|additionalHeightBoost i16@24|reserved u16@26; MaxRecords=41",
            "wallClock", "DateTimeOffset.UtcNow Unix ms on the shared machine clock (published as wallMs)",
            "localScriptDriven", false, "behaviorStateMachinePumped", false,
            "validated", mouserValidated, "passed", mouserPassed,
            "harnessFailed", mouserHarnessFailed, "harnessReason", mouserHarnessReason,
            "status", mouserHarnessFailed ? "FAIL_HARNESS"
                : mouserPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "checks", mouserChecks, "conclusions", conclusions,
            "unobserved", mouserUnobserved.Count > 0, "unobservedItems", mouserUnobserved,
            "evidenceNotes", mouserEvidenceNotes,
            "prefabScan", mouserPrefabRow,
            "rounds", isA ? mouserRounds : null,
            "shardRows", mouserShardRows, "shardRowCount", mouserShardRows.Count,
            "counters", MouserCountersRow(),
            "captures", mouserCaptures,
            "windowFrames", mouserObservedFrames,
            "requestedSeconds", mouserRequestedSeconds,
            "rootSubstitutionUsed", false,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaProblem", instanceArenaProblem,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "arenaOpenCells", instanceArenaOpenCells, "arenaTotalCells", instanceArenaTotalCells,
            "arenaIdentity", instanceArenaIdentity,
            "boundary", "Original Mouser prefab only, discovered from the live EnemyDatabase by the "
                + "ticket GUID and spawned through AIActor.Spawn; role A only calls the original spawn "
                + "and native lethal damage path; role B never drives native AI/damage or a local script.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
        {
            Log("MOUSER-PARTS EVIDENCE-SERIALIZE-FAIL " + result.FormattedMessages);
            return;
        }
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        Log("MOUSER-PARTS EVIDENCE rows=" + mouserShardRows.Count.ToString(CultureInfo.InvariantCulture)
            + " passed=" + (mouserPassed ? 1 : 0) + " harnessFailed=" + (mouserHarnessFailed ? 1 : 0));
    }
}
