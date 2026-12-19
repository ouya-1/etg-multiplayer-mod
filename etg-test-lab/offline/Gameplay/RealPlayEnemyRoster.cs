// #368 data-driven enemy roster phase (the shared fixture the #368-#371 enemy presentation umbrellas
// ask for: spawn every listed GUID, let its own behaviours run, compare both ends).
//
// Enabled only when the environment variable ETGM_PROBE_ENEMY_ROSTER names a roster file (one
// "guid<TAB>label[<TAB>buddyGuid[<TAB>N|S|E|W]]" per line, '#' comments allowed); without it the
// floor-progression run is unchanged. A buddy is spawned first and left alive during the dwell, for enemies
// whose named VFX only play when they have an ally to buff or summon for; it is cleared with the other
// leftovers. N/S/E/W places the entry on that side of the host player (cardinal-aligned, for charge and
// directional attacks that only start on an aligned target) instead of on the ring around the room centre.
// An optional fifth column holds ';'-separated options for that entry: dwell=SECONDS overrides the dwell;
// rootpose (#369 gauge) appends this body's real transform XYZ, HealthHaver.IsDead/current health and, while
// it is still in the product's own enemyStates table, that same state's sampleSeq/net/lastPacket/lastPoseAt
// to the existing ROSTER-ROOT-STATE rows. Every row is a probe poll (not a wire TX/RX receipt); the position
// is never part of the change key (the 3000-line budget stays per clip/frame plus the real state seq/dead).
// ghost lets other rigidbodies pass through the host's players and their companions during the dwell (so a
// charge that is aimed at the player goes through the player and its followers);
// steps=N lands N non-lethal hits of 40% max health spread over the dwell (for enemies whose later attacks
// unlock at health thresholds); nounseal turns the entry's native KillOnRoomUnseal off during the dwell (a
// reinforcement such as GrimReaper otherwise kills itself as soon as it has spawned in the unsealed
// entrance room); lane (N/S entries) first moves the host player along its row to a column whose vertical
// rays end on the tilemap on both sides, so a vertical charge through the player ends on a wall (the start
// column has a Candle 2.9 units up and the remote player's target proxy beside the player).
// transmog=SOURCE spawns SOURCE instead of the listed GUID and then asks that source's own native
// `AIActor.Transmogrify(listed prefab, VFX_Item_Spawn_Poof)` to run once, mid-dwell: that call is what turns a
// BulletKin into a Chicken/Snake in the real game, and the transformed body is a *different* actor, so the
// window has to watch the transformed actor, not the listed one. Read-only from the fixture's side; the
// transform itself is the game's own public entry point.
// endform=1 makes a form controller whose transition only runs on its own AI tick run for the dwell:
// GripMaster's `m_isEnemy` flips inside `Update()` via `End()`, and the spawned instance in a cleared entrance
// room is killed (hp -> 0) before that tick ever reaches it, so the window never contains the form at all.
// This only asks the controller's own public `End()` to run; everything else stays native and read-only.
// form samples the form-controller state of every spawned entry on both ends (#371): the native
// controller value (same adapters the product's 0xD4 channel reads), plus the parts of it that are visible
// in the world -- renderer colour/material, per-body-part enable state, shadow sprite and (for T-Bulon's
// goop) the doer's radius -- so a "the state value matched" claim is not mistaken for "the form looks right".
// shoot: the entry's terminal is a normal-gun window (#154 PedestalMimic) -- after the dwell, read that
// body's wire id once, then let the caller's already-equipped native Mask_Gun walk/aim/fire through the
// existing CombatTick for at most 30 s while sampling that body's death/attach facts every frame. Only a
// real natural death (cached HealthHaver.IsDead or that body's native OnPreDeath) passes; this mode never
// kills, erases, clears leftovers or refills players, and no natural death is an explicit FAIL.
// wall chooses two floor cells below a north wall and uses the integer native spawn overload, retaining
// ConfigureOnPlacement's wall alignment. replay=CLIP temporarily drives three native Once cycles on one
// child animator, restarting inside AnimationCompleted (no sampled Playing=0 between cycles). Every flag
// is restored before the kill and the player is moved back after the entry.
// It runs once, on floor 1, after the floor's peer exchange and before any clearing:
//   * Role A spawns each roster GUID through the native AIActor.Spawn in its current (entrance) room,
//     wakes the behaviour speculator / shooter / bullet bank against the host player, keeps the
//     players alive, dwells, then kills it through the native HealthHaver.ApplyDamage path (so the
//     death-time VFX and OnPreDeath run natively) along the host player's line of fire (player -> enemy,
//     so directional death variants follow the side the enemy stands on) and removes any leftovers it
//     caused (split children, summons) before the next entry, falling back to the native EraseFromExistence.
//   * Role B only waits for A's done marker while keeping its own players alive.
// The fixture never touches product state. The evidence is the product's own [enemy-vfx] trace on
// both ends (ETGM_ENEMY_VFX_TRACE=1); this file only logs the roster identity and per-entry times on
// the same Environment.TickCount clock the product trace uses.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const float EnemyRosterDwellDefault = 9f;
    private const float EnemyRosterPostDeathSeconds = 2.5f;
    private const float EnemyRosterSpawnRadius = 4f;
    // observation=death（#370）：逐帧只读采样这一具自己的健康值、根动画与 OnPreDeath 组件，
    // 给「客机在主机 OnPreDeath 后 30 帧/500 ms 内进入脱落阶段」补上**主机侧的事实时点**
    // 与「原生死亡动画到底有没有走到触发帧」。它不改变任何产品状态，只在每次变值时写一行。
    private const int EnemyRosterDeathRingMax = 4096;
    // 客机根读数每一具（每一次新生成）的行数上限：够覆盖整个停留窗（30 s × 60 fps 的状态变化远小于此），
    // 又不让场景里同 GUID 的既有复制体把日志撑爆。
    private const int EnemyRosterRootLineMax = 3000;

    private static string EnemyRosterPath
    {
        get { return Environment.GetEnvironmentVariable("ETGM_PROBE_ENEMY_ROSTER"); }
    }

    private bool EnemyRosterRequested { get { return !string.IsNullOrEmpty(EnemyRosterPath); } }

    // 调用点专用：无论 requested 与否都打一行，回答「进程里到底读没读到那个环境变量」。
    // 没有这一行时，「roster 没跑」分不清是环境变量没传到、还是调用点没被走到。
    private void EnemyRosterGateLog()
    {
        string path = EnemyRosterPath;
        Log("ROSTER-GATE requested=" + (EnemyRosterRequested ? 1 : 0)
            + " path=" + (path == null ? "<null>" : path)
            + " role=" + role);
    }

    private static uint EnemyRosterClock() { return unchecked((uint)Environment.TickCount); }

    // 客机采样循环（`EnemyRosterRootSample`）与主机循环共用的一种开关：名单里有任何一具要 `form` 就打开。
    private static bool EnemyRosterFormWatch;
    // rootpose（#369 量具）：名单里任何一具显式开了 `rootpose` 就打开。只决定
    // `EnemyRosterRootEmit` 是否把这一具的**实际** transform/健康/产品 state 缓存字段尾追加到既有行里；
    // 关着时既有字段、顺序与去重键完全不变。
    private static bool EnemyRosterRootPoseWatch;
    // parts（#318 `jammed-replica-body-parts` 量具）：名单里任何一具显式开 `parts` 就打开。
    // 只读两端「本端身体节段精灵」的材质 shader —— 主机读 `BashelliskHeadController.Body` 的原生节段，
    // 客机读产品建出来的 `EtgmBossPart_*` 视图。这个量具存在的原因：客机节段不在
    // `healthHaver.bodySprites` 里（那是 `BashelliskBodyController.cs:68` 主机侧才做的事），
    // 产品的 `JAMMED-BODY` 探针因此看不到它们，黑化换了没有只能由夹具自己读。
    private static bool EnemyRosterPartWatch;
    private readonly Dictionary<string, string> enemyRosterPartLogged = new Dictionary<string, string>();
    private bool partShot;

    private IEnumerator RunEnemyRoster()
    {
        string path = EnemyRosterPath;
        // 无条件回显：`RunEnemyRoster` 只在调用点被判为 requested 时才会进到这里，
        // 所以这一行回答的是「进了以后读到什么」，而调用点那行回答「进没进」。
        Log("ROSTER-GATE inside=1 path=" + (path == null ? "<null>" : path));
        List<string> guids = new List<string>();
        List<string> labels = new List<string>();
        List<string> buddies = new List<string>();
        List<string> places = new List<string>();
        List<string> options = new List<string>();
        List<bool> shootOptions = new List<bool>();
        bool shootMode = false;
        bool rootPoseMode = false;
        try
        {
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] parts = line.Split('\t');
                guids.Add(parts[0].Trim());
                labels.Add(parts.Length > 1 ? parts[1].Trim().Replace(' ', '_') : "-");
                buddies.Add(parts.Length > 2 && parts[2].Trim().Length > 0 ? parts[2].Trim() : null);
                places.Add(parts.Length > 3 && parts[3].Trim().Length > 0 ? parts[3].Trim().ToUpperInvariant() : null);
                string optionText = parts.Length > 4 ? parts[4].Trim() : "";
                options.Add(optionText);
                bool entryShoot = EnemyRosterOptionFlag(optionText, "shoot");
                shootOptions.Add(entryShoot);
                if (entryShoot) shootMode = true;
                if (EnemyRosterOptionFlag(optionText, "rootpose")) rootPoseMode = true;
            }
        }
        catch (Exception error)
        {
            Log("ROSTER-FAIL read path=" + path + " " + error.GetType().Name + ": " + error.Message);
        }
        // 默认名单（无 `rootpose`）保持旧行为：这一位关着时 Emit 的去重键与字段一个字节都不变。
        EnemyRosterRootPoseWatch = rootPoseMode;
        float dwell = EnemyRosterDwellDefault;
        float parsed;
        string dwellText = Environment.GetEnvironmentVariable("ETGM_PROBE_ENEMY_ROSTER_DWELL");
        if (dwellText != null && float.TryParse(dwellText, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
            && parsed >= 2f && parsed <= 60f) dwell = parsed;
        Log("ROSTER begin role=" + role + " entries=" + guids.Count
            + " dwell=" + dwell.ToString("0.0", CultureInfo.InvariantCulture) + " tc=" + EnemyRosterClock());
        // #202/#371：这里只一次性设置可视量具开关；phantom 选项在每个 Spawn 返回后独立处理。
        EnemyRosterKeybulletVisualArm(guids, options);
        // parts（#318）：两端共用同一个开关，必须在角色分流**之前**定下来 —— 只在客机分支里设
        // 会让主机一条 `ROSTER-PART-SHADER` 都不写，两端就没有可比对照（-318jam9 实际发生过）。
        EnemyRosterPartWatch = false;
        for (int i = 0; i < options.Count; i++)
            if (EnemyRosterOptionFlag(options[i], "parts")) EnemyRosterPartWatch = true;
        string donePath = Path.Combine(root, "A-enemy-roster-done.ok");
        if (role != "A")
        {
            float budget = 180f;
            for (int i = 0; i < guids.Count; i++)
                budget += EnemyRosterOptionFloat(options[i], "dwell", dwell, 2f, 120f) + EnemyRosterPostDeathSeconds + 6f;
            bool rootWatch = false;
            // `attach` 也要打开客机这一侧的采样循环：挂点清点挂在同一个发射点里（两个标志共用一次巡检，
            // 不额外加每帧开销）。
            for (int i = 0; i < options.Count; i++)
            {
                if (EnemyRosterOptionFlag(options[i], "root") || EnemyRosterOptionFlag(options[i], "attach")
                    || EnemyRosterOptionFlag(options[i], "form") || EnemyRosterOptionFlag(options[i], "rootpose")
                    || EnemyRosterOptionFlag(options[i], "parts"))
                    rootWatch = true;
            }
            // 形态采样是**独立**的一路：`transmog` 的源怪与变形结果都不在名单里，只要有一具要 `form`，
            // 客机这一侧就得对产品表里每一具都采样（采样函数自己按 guid 记账）。
            // #432 R1 客机那一半：产品在客机建的绿火位与两股火苗计数。
            bool greenWatch = false;
            for (int i = 0; i < options.Count; i++)
                if (EnemyRosterOptionFlag(options[i], "greenfire")
                    || EnemyRosterOptionText(options[i], "greenfire") == "direct") greenWatch = true;
            // #448 R1 客机那一半：产品为同伴建的头顶标。
            bool luteWatch = false;
            bool luteClientSpawn = false;
            for (int i = 0; i < options.Count; i++)
            {
                if (EnemyRosterOptionFlag(options[i], "lute")) luteWatch = true;
                // 轮换：客机自己也造 Dog + 506 并开火，主机侧只读产品代理。
                if (EnemyRosterOptionFlag(options[i], "luteclient"))
                {
                    luteWatch = true; luteClientSpawn = true;
                    // 客机侧也要置：`EnemyRosterLuteSample` 用它决定本端是持有端还是观察端。
                    luteClientMode = true;
                }
            }
            bool luteClientSpawned = false;
            // #446 R1 客机那一半：产品代理上的真实 clip/frame/FlipX。
            bool knightWatch = false;
            bool knightClient = false;
            for (int i = 0; i < options.Count; i++)
            {
                if (EnemyRosterOptionFlag(options[i], "knight")) knightWatch = true;
                if (EnemyRosterOptionFlag(options[i], "knightclient"))
                {
                    knightWatch = true; knightClient = true;
                    // 客机侧也要置：`EnemyRosterKnightSample` 用 `knightObserveProxy` 决定
                    // 「本端是持有端还是观察端」。只在主机循环里设会让客机误判成代理端，
                    // 而客机这一窗恰恰是**持有**那具的。
                    knightObserveProxy = true;
                }
            }
            // R1 的「主客轮换持有者」：`knightclient` 让**客机**自己也造一具真实君坎并走动，
            // 主机侧则只观察产品在它那边建出来的代理。两端各持一次，合起来覆盖两个方向。
            bool knightClientSpawned = false;
            // #495 R1 客机那一半：产品自己的 Rage 余数在身体隐藏后还累不累。
            bool rageWatch = false;
            for (int i = 0; i < options.Count; i++)
                if (EnemyRosterOptionFlag(options[i], "rage")) rageWatch = true;
            EnemyRosterFormWatch = false;
            for (int i = 0; i < options.Count; i++)
                if (EnemyRosterOptionFlag(options[i], "form")) EnemyRosterFormWatch = true;
            // stun（#456 R1 的客机那一半）：主机施加星环后，只有这一端能回答「产品副本有没有把环带过来」。
            // 第一版把它只挂在主机分支里，客机一行都不写，`who=client` 读的其实是主机进程内的副本表。
            bool stunWatch = false;
            for (int i = 0; i < options.Count; i++)
                if (EnemyRosterOptionFloat(options[i], "stun", 0f, 0f, 60f) > 0f
                    || EnemyRosterOptionFloat(options[i], "stungun", 0f, 0f, 10000f) > 0f) stunWatch = true;
            // #434 R1/R2 客机那一半：产品在客机建出来的晶体在 `statusCrystalClient` 里，
            // 只有这一端能回答「客机有没有把同一批实例画出来」。
            bool crystalWatch = false;
            for (int i = 0; i < options.Count; i++)
                if (EnemyRosterOptionFloat(options[i], "crystangun", 0f, 0f, 10000f) > 0f) crystalWatch = true;
            // parts（#318）：开关已在角色分流之前定好（两端共用），这里不再重设。
            // root（#370 判据第 1 条）：客机自己对**副本根动画器**的逐帧只读采样。票面要的是
            // 「客机在主机进入该相位后 30 帧/500 ms 内对应 clip 名一致，frame 差不超过 2」，
            // 这一条只能由客机副本的根 clip/帧回答；产品没有这个只读出口，子动画通道（#369）
            // 也不覆盖根身体（那正是票面禁止代证的那一项）。
            Dictionary<string, EnemyRosterRoot> roots = rootWatch
                ? EnemyRosterRootBegin(guids, labels) : new Dictionary<string, EnemyRosterRoot>();
            // 生命周期 watch 只在名单显式开 `root` 时创建；attach/form 共用同一巡检，输出保持不变。
            bool rootLife = false;
            for (int i = 0; i < options.Count; i++)
                if (EnemyRosterOptionFlag(options[i], "root")) rootLife = true;
            float rootUntil = Time.realtimeSinceStartup + budget;
            yield return Wait("enemy roster host done", delegate
            {
                if (!shootMode) EnemyRosterKeepPlayersAlive();
                if (greenWatch) EnemyRosterGreenFireSample("-", -1);
                if (luteClientSpawn && !luteClientSpawned)
                {
                    PlayerController self = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
                    if (self != null)
                    {
                        EnemyRosterLuteShoot(null, -1, "client");
                        luteClientSpawned = true;
                    }
                }
                if (luteClientSpawned && luteWalk)
                {
                    PlayerController self = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
                    if (self != null)
                    {
                        float now = Time.realtimeSinceStartup;
                        if (now >= luteNextPulseAt)
                        {
                            luteNextPulseAt = now + 2.0f;
                            luteWalkDir = -luteWalkDir;
                            try { self.ForceMoveToPoint(self.CenterPosition + new Vector2(luteWalkDir * 3.5f, 0f), 0f, 1.8f); }
                            catch (Exception) { }
                        }
                    }
                }
                if (luteWatch) EnemyRosterLuteSample(null, -1);
                if (knightClient)
                {
                    PlayerController self = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
                    if (self != null && !knightClientSpawned)
                    {
                        EnemyRosterKnightSpawn(self);
                        knightClientSpawned = true;
                    }
                    if (knightClientSpawned) EnemyRosterKnightWalk(self, 0f, 0f);
                }
                if (knightWatch) EnemyRosterKnightSample(-1);
                if (rageWatch)
                {
                    // **客机是观察方，不是使用者**：产品里 `TickMeterPresentation` 只给**别人的 ghost**
                    // 发烟（`src/EtgMultiplayerMeters.cs:158-176`），`LocalRageActive` 读的是本端玩家
                    // 自己背包里的 `RagePassiveItem`（`:110-126`）。所以 Rage 物品必须由**主机玩家**
                    // 持有（roster 的 `EnemyRosterWake` 已把敌人 AI 目标设成主机玩家，主机玩家才真挨打），
                    // 客机只读自己这边给 A 的 ghost 发了多少烟。
                    // 前四窗把 353 给了客机，方向反了：客机那具 GunNut 是**无 AI 副本**，永远不会开枪
                    //（`src/EtgMultiplayerMod.cs:3062-3064`「replicas do not run the wake-up AI」）。
                    EnemyRosterRageSample("client");
                }
                if (rootWatch) EnemyRosterRootSample(roots, rootUntil, rootLife);
                if (stunWatch) EnemyRosterStunSampleProduct();
                if (crystalWatch) EnemyRosterCrystalSampleClient();
                if (shootMode)
                    foreach (EnemyRosterRootLife life in enemyRosterRootLives.Values)
                    {
                        if (life.gone || life.deathShot || life.actor == null) continue;
                        tk2dSpriteAnimator animator = life.actor.spriteAnimator;
                        if (animator == null || animator.CurrentClip == null
                            || animator.CurrentClip.name != "die" || animator.CurrentFrame < 3) continue;
                        long shotTc = EnemyRosterClock();
                        CaptureProbeScreenshot(Path.Combine(Path.Combine(output, "roster-death"),
                            life.guid + "-" + role + "-die-tc" + shotTc + ".png"));
                        Log("ROSTER-DEATH-SHOT role=" + role + " guid=" + life.guid + " wireId=" + life.wireId
                            + " instance=" + life.instance + " frame=" + animator.CurrentFrame + " tc=" + shotTc);
                        life.deathShot = true;
                    }
                return File.Exists(donePath);
            }, budget);
            if (rootWatch) EnemyRosterRootEnd(roots);
            Log("ROSTER end role=" + role + " tc=" + EnemyRosterClock());
            yield break;
        }

        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        RoomHandler room = player == null ? null : player.CurrentRoom;
        if (player == null || room == null)
        {
            Log("ROSTER-FAIL no native player/room on the host");
            File.WriteAllText(donePath, "no-room");
            yield break;
        }
        HashSet<int> baseline = new HashSet<int>();
        foreach (AIActor existing in StaticReferenceManager.AllEnemies)
            if (existing != null) baseline.Add(existing.GetInstanceID());
        Log("ROSTER room=" + room.GetRoomName() + " baselineEnemies=" + baseline.Count);
        // rootpose：主机侧也生成同一张按 GUID 的槽表，行格式与客机完全一致（同一份 Emit）；
        // 未开 rootpose 时为 null，主机多一行日志都不写。
        Dictionary<string, EnemyRosterRoot> poseRoots = rootPoseMode ? EnemyRosterRootBegin(guids, labels) : null;
        int spawned = 0, missing = 0, killed = 0, erased = 0;
        for (int i = 0; i < guids.Count; i++)
        {
            AIActor prefab = null;
            try { prefab = EnemyDatabase.GetOrLoadByGuid(guids[i]); }
            catch (Exception) { prefab = null; }
            if (prefab == null)
            {
                missing++;
                Log("ROSTER-MISS idx=" + i + " guid=" + guids[i] + " label=" + labels[i] + " reason=prefab");
                continue;
            }
            // transmog：生成源怪，驻留中途调它自己的 `Transmogrify`，之后观测的是**变形出来的那一具**。
            AIActor transmogTarget = null;
            string transmogSource = EnemyRosterOptionText(options[i], "transmog");
            if (transmogSource != null)
            {
                transmogTarget = prefab;
                AIActor sourcePrefab = null;
                try { sourcePrefab = EnemyDatabase.GetOrLoadByGuid(transmogSource); }
                catch (Exception) { sourcePrefab = null; }
                if (sourcePrefab == null)
                {
                    missing++;
                    Log("ROSTER-MISS idx=" + i + " guid=" + guids[i] + " label=" + labels[i]
                        + " reason=transmog-source:" + transmogSource);
                    continue;
                }
                prefab = sourcePrefab;
            }
            if (buddies[i] != null)
            {
                AIActor buddyPrefab = null;
                try { buddyPrefab = EnemyDatabase.GetOrLoadByGuid(buddies[i]); }
                catch (Exception) { buddyPrefab = null; }
                AIActor buddy = null;
                if (buddyPrefab != null)
                {
                    try
                    {
                        buddy = AIActor.Spawn(buddyPrefab, EnemyRosterSpawnPoint(room, player, i + 31, buddyPrefab), room,
                            true, AIActor.AwakenAnimationType.Default, true);
                    }
                    catch (Exception) { buddy = null; }
                }
                if (buddy != null) EnemyRosterWake(buddy, player, i);
                Log("ROSTER-BUDDY idx=" + i + " guid=" + buddies[i] + " spawned=" + (buddy != null ? 1 : 0)
                    + " tc=" + EnemyRosterClock());
            }
            Vector2? laneHome = places[i] != null && EnemyRosterOptionFlag(options[i], "lane")
                ? EnemyRosterLane(room, player, i) : null;
            bool wall = EnemyRosterOptionFlag(options[i], "wall");
            IntVector2? wallCell = wall ? EnemyRosterWallCell(room, player, i) : null;
            if (wall && !wallCell.HasValue)
            {
                missing++;
                if (laneHome.HasValue) EnemyRosterWarp(player, laneHome.Value);
                Log("ROSTER-MISS idx=" + i + " guid=" + guids[i] + " reason=wall-precondition");
                continue;
            }
            Vector2 at = wallCell.HasValue ? wallCell.Value.ToCenterVector2()
                : places[i] != null ? EnemyRosterSidePoint(room, player, places[i], prefab)
                : EnemyRosterSpawnPoint(room, player, i, prefab);
            // curse=N（#318 jammed-replica-body-parts）：让**任意**敌人合法进入原生黑化分支。
            //
            // 必须**在 Spawn 之前**设：原生在 `AIActor.Start()` 里掷黑化
            //（`CheckForBlackPhantomness`，`decompiled/AIActor.cs:1024` 调用，`:1885-1901` 实现），
            // 那之后改诅咒对已经生成的这一具不起作用。
            //
            // 为什么不用 `phantom=1`：那条直接写 `AIActor.ForceBlackPhantom`，且只放行两个
            // Keybullet GUID，Boss 走不到。这里只按给定值设玩家诅咒，走**原生**
            // `PlayerStats.SetBaseStatValue(StatType.Curse, N)` + `RecalculateStats`
            // （与 `etg-test-lab/offline/Infrastructure/FourPlayerCurseScenario.cs:152-156` 同一做法）；掷骰仍由原生做，
            // 夹具不写 `ForceBlackPhantom`、不调 `BecomeBlackPhantom`、不改概率，
            // 事后如实回报这一具最终有没有黑化。未请求时一个字节都不写。
            EnemyRosterCurseRequest(options[i], i, guids[i]);
            AIActor actor = null;
            try
            {
                actor = wallCell.HasValue
                    ? AIActor.Spawn(prefab, wallCell.Value, room, false, AIActor.AwakenAnimationType.Default, true)
                    : AIActor.Spawn(prefab, at, room, true, AIActor.AwakenAnimationType.Default, true);
            }
            catch (Exception error)
            {
                Log("ROSTER-MISS idx=" + i + " guid=" + guids[i] + " label=" + labels[i]
                    + " reason=spawn:" + error.GetType().Name);
                actor = null;
            }
            if (actor == null)
            {
                if (laneHome.HasValue) EnemyRosterWarp(player, laneHome.Value);
                missing++;
                continue;
            }
            spawned++;
            // curse=N 的事后读数：掷骰是原生做的，夹具只如实回报这一具最终有没有黑化。
            EnemyRosterPhantomForceApply(actor, options[i], i, guids[i]);
            if (EnemyRosterOptionText(options[i], "curse") != null) EnemyRosterCurseReport(actor, i, guids[i]);
            // phantom（#371/#202）：只在点名请求的那一具上、在**任何 yield 之前**的最窄位置立门禁。
            // 未请求的条目在这里一个字节都不写，旧名单输出保持不变。
            EnemyRosterPhantomRequest(actor, guids[i], options[i], i, "post-spawn");
            EnemyRosterWake(actor, player, i);
            Log("ROSTER-SPAWN idx=" + i + " guid=" + guids[i] + " label=" + labels[i] + " name=" + prefab.name
                + (places[i] != null ? " place=" + places[i] : "")
                + " tc=" + EnemyRosterClock() + " at=" + at.x.ToString("0.00", CultureInfo.InvariantCulture)
                + "," + at.y.ToString("0.00", CultureInfo.InvariantCulture)
                + " ai=" + (actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled ? 1 : 0));
            // attach（#369 判据第 2 条）：主机侧也做一次同样的只读挂点清点，两端才有可比的读数。
            // 只读，和客机侧同一份实现（`EnemyRosterAttachments`）。
            if (EnemyRosterOptionFlag(options[i], "attach"))
                EnemyRosterAttachments(actor, guids[i], "host");
            string replay = EnemyRosterOptionText(options[i], "replay");
            if (replay != null) yield return EnemyRosterReplay(actor, i, replay);
            // endform：让「只在自身 AI tick 里翻形态」的控制器真的翻一次（GripMaster 的 m_isEnemy）。
            // `End()` 走哪一支由私有 `m_shouldBecomeEnemy` 决定（`GripMasterController.cs:154`）：
            // 置位 → 变敌人；不置位 → `ApplyDamage(10000)` 自杀。原生只在 `Start()` 里按
            // `ShouldBecomeEnemy()` 掷骰置这一位（`:72`），prefab 又是 `Grip_StartAsEnemy=0`、
            // `BecomeEnemyChance=0.2`，所以直接调 `End()` 永远走自杀支。这里补的正是原生掷中之后
            // 会做的那一步，再走同一个公开入口；不写 `m_isEnemy`、不碰其它状态。
            if (EnemyRosterOptionFlag(options[i], "endform"))
            {
                GripMasterController grip = actor.GetComponent<GripMasterController>();
                if (grip != null)
                {
                    try
                    {
                        if (EnemyRosterGripMasterShouldBecomeEnemy != null)
                            EnemyRosterGripMasterShouldBecomeEnemy.SetValue(grip, true);
                        grip.End(false);
                        // 把「翻没翻成」一次记全：`State`/`HasBeenAwoken` 决定 `invisibleUntilAwaken`
                        // 会不会在下一帧把 `IsGone` 又压回 true（`AIActor.cs:1037-1044`）。
                        Log("ROSTER-ENDFORM idx=" + i + " guid=" + guids[i] + " grip=1 shouldBecome=1"
                            + " isEnemy=" + (EnemyRosterInt(EnemyRosterGripMasterEnemy, grip))
                            + " state=" + actor.State + " awoken=" + (actor.HasBeenAwoken ? 1 : 0)
                            + " gone=" + (actor.IsGone ? 1 : 0) + " tc=" + EnemyRosterClock());
                    }
                    catch (Exception error)
                    {
                        Log("ROSTER-ENDFORM idx=" + i + " guid=" + guids[i] + " failed=" + error.GetType().Name);
                    }
                }
            }
            if (EnemyRosterOptionFlag(options[i], "reveal"))
                yield return EnemyRosterReveal(actor, player, i);
            float entryDwell = EnemyRosterOptionFloat(options[i], "dwell", dwell, 2f, 120f);
            bool ghost = EnemyRosterOptionFlag(options[i], "ghost");
            bool shoot = shootOptions[i];
            int steps = (int)EnemyRosterOptionFloat(options[i], "steps", 0f, 0f, 4f);
            List<SpeculativeRigidbody> ghosted = ghost ? EnemyRosterGhost(player, i) : new List<SpeculativeRigidbody>();
            KillOnRoomUnseal unsealKill = EnemyRosterOptionFlag(options[i], "nounseal")
                ? actor.GetComponent<KillOnRoomUnseal>() : null;
            if (unsealKill != null) unsealKill.enabled = false;
            if (options[i].Length > 0)
                Log("ROSTER-OPTIONS idx=" + i + " dwell=" + entryDwell.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ghost=" + (ghost ? 1 : 0) + " ghosted=" + ghosted.Count + " steps=" + steps
                    + " nounseal=" + (unsealKill != null ? 1 : 0));
            float started = Time.realtimeSinceStartup;
            float until = started + entryDwell;
            int landed = 0;
            // #456 R1/R2：`stun=秒` 走原生 `BehaviorSpeculator.Stun(duration, false)`，
            // 它内部 `PlayEffectOnActor("Global VFX/VFX_Stun")` 并把结果记进私有
            // `m_extantStunVFX`（`decompiled/BehaviorSpeculator.cs:414-443`）。夹具不自己建环，
            // 只在驻留期间**读**这一具的 `m_extantStunVFX` 是否非空。
            float stunDuration = EnemyRosterOptionFloat(options[i], "stun", 0f, 0f, 60f);
            bool stunLanded = false;
            // #116 T-unjam：`unjam=秒` 到点调**原生** `AIActor.UnbecomeBlackPhantom()`
            // （`decompiled/AIActor.cs:1940`）——正是原生 Boo 房 / `BuffEnemiesBehavior.EndContinuousUpdate`
            // 用来解除的那同一个入口（`decompiled/BooRoomChallengeModifier.cs:103`、
            // `decompiled/BuffEnemiesBehavior.cs:209`）。夹具不写 `m_championType`、不碰材质。
            // 0 = 不解除，旧名单输出不变。
            float unjamAfter = EnemyRosterOptionFloat(options[i], "unjam", 0f, 0f, 120f);
            bool unjamLanded = false;
            // #456 R1：`stungun=539`（Boxing Glove Gun）走真实枪击，不用上面那条直调。
            int stunGunId = (int)EnemyRosterOptionFloat(options[i], "stungun", 0f, 0f, 10000f);
            if (stunGunId > 0) stunGunPickupId = stunGunId;
            bool stunShotDone = false;
            // #432 R1：`greenfire=1` 走原生草叉协同——装备 336（带 TransformGunSynergyProcessor，
            // SynergyToCheck=337 PITCHPERFECT）→ 把 337 加进玩家的 ActiveCustomSynergies →
            // 处理器自己 `TransformToTargetGun(722)`，之后打的是 722 的绿火弹。
            // `greenfire` 走协同变身（336→722）；`greenfire=direct` 直接装 722，用来分开
            // 「绿火这一路通不通」与「协同变身这条入口通不通」两个问题。
            // `greenfire`（裸 flag）走协同变身；`greenfire=direct` 直接装 722，用来分开
            // 「绿火这一路通不通」与「协同变身这条入口通不通」两个问题。
            bool greenDirect = EnemyRosterOptionText(options[i], "greenfire") == "direct";
            bool greenFire = EnemyRosterOptionFlag(options[i], "greenfire") || greenDirect;
            bool greenShotDone = false;
            // #434 R1/R2：`crystangun=<id>`（223=Cold45 冻结 / 626=Elimentaler 奶酪）走真实枪击，
            // 让原生 `GameActorFreezeEffect` / `GameActorCheeseEffect` 自己在门限后挑资源、造晶体。
            int crystalGunId = (int)EnemyRosterOptionFloat(options[i], "crystangun", 0f, 0f, 10000f);
            bool crystalHeal = EnemyRosterOptionFlag(options[i], "crystalheal");
            bool crystalShotDone = false;
            // #448 R1：`lute` 让玩家持 506 鲁特琴、对真实 Dog 同伴开火，让原生
            // `CompanionController.Update` 自己按 `CurrentGun.LuteCompanionBuffActive` 建头顶标。
            bool luteMode = EnemyRosterOptionFlag(options[i], "lute");
            if (EnemyRosterOptionFlag(options[i], "lutewalk")) luteWalk = true;
            if (EnemyRosterOptionFlag(options[i], "lutepulse")) lutePulse = true;
            if (EnemyRosterOptionFlag(options[i], "luteclient")) luteClientMode = true;
            if (EnemyRosterOptionFlag(options[i], "luteretire")) luteRetire = true;
            if (EnemyRosterOptionFlag(options[i], "luteorbital")) luteOrbital = true;
            bool luteShotDone = false;
            // #446 R1：`knight` 生成真实君坎（580 SackKnightBoon 的同伴 guid）并让主玩家左右来回走，
            // 两端逐帧读同一具同伴的真实 clip/frame/FlipX。位置推进与朝向全由原生
            // `CompanionFollowPlayerBehavior` / `AIAnimator` 决定，夹具不写 FlipX、不选 clip。
            bool knightMode = EnemyRosterOptionFlag(options[i], "knight");
            bool knightClientMode = EnemyRosterOptionFlag(options[i], "knightclient");
            if (EnemyRosterOptionFlag(options[i], "knightretire")) knightRetire = true;
            if (knightClientMode) knightObserveProxy = true;
            bool knightSpawned = false;
            // #495 R1：`rage` 给主玩家真实 Rage 物品（353），中途用 662 奶酪变身把身体隐藏，
            // 看客机侧的 Rage 黑烟有没有停止新增。可见性走原生 `PlayerController.IsVisible`
            //（`:856/:866/:867` → `:7532/:7554` 关身体 renderer、保留 root），夹具不写 renderer。
            // 方向：**主机玩家持 353、客机是观察方**。`TickMeterPresentation` 只给**别人的 ghost**
            // 发烟（`src/EtgMultiplayerMeters.cs:158-176`），`LocalRageActive` 读的是本端玩家自己背包里
            // 那个 `RagePassiveItem`（`:110-126`）；而 roster 的 `EnemyRosterWake` 把敌人 AI 目标设成
            // 本端 PrimaryPlayer，客机那具是**无 AI 副本**（`src/EtgMultiplayerMod.cs:3062-3064`），
            // 永远不会开枪。所以挨打的只能是主机玩家，客机只负责读自己这边的烟。
            bool rageMode = EnemyRosterOptionFlag(options[i], "rage");
            rageHideSeconds = EnemyRosterOptionFloat(options[i], "ragehide", 0f, 0f, 60f);
            // `ragestealth`：R2 的「stealth-only 仍发 Rage」。原生隐身走
            // `GameActor.SetIsStealthed(true, reason)`（`decompiled/GameActor.cs:278`，
            // `CardboardBoxItem` 用的同一个入口），它**不进** `PresHiddenMask`
            //（`src/EtgMultiplayerPlayerPresentation.cs:45` 只有 Link/BodyResource/ShooterHidden），
            // 所以产品这一侧的 `visible` 应当仍为 1、黑烟照发。
            bool rageStealth = EnemyRosterOptionFlag(options[i], "ragestealth");
            bool rageApplied = false, rageHidden = false;
            float? rageFirstSeen = null;
            // observation=death：边跑边记这一具的死亡链事实（只读）。
            EnemyRosterDeathDeath deathWatch = EnemyRosterOptionFlag(options[i], "death")
                || EnemyRosterOptionText(options[i], "death") != null
                ? EnemyRosterDeathBegin(actor, i, options[i]) : null;
            // attach 采样的**驻留期**上报：一个父节点只要在 `SetActive(true)` 下出过一次带 `gun` 子的手节点，
            // 就说明这一具在原生路径里**真的**走到了「手被启用 → `Start` 造枪」。否则 `-370ac` 那种
            // 「只在生成那一刻记一行」的读数无法区分「主机 25 秒里从来没启用过手」与「启用了但夹具没再看」。
            bool attachEachFrame = EnemyRosterOptionFlag(options[i], "attach");
            bool formEachFrame = EnemyRosterOptionFlag(options[i], "form");
            bool transmogPending = transmogTarget != null;
            while (Time.realtimeSinceStartup < until)
            {
                if (!shoot) EnemyRosterKeepPlayersAlive();
                // transmog：驻留走到一半时，用原生入口把这一具变成票面点名的那一只，之后观测新的那一具。
                if (transmogPending && Time.realtimeSinceStartup >= started + entryDwell * 0.5f)
                {
                    transmogPending = false;
                    try
                    {
                        GameObject poof = (GameObject)ResourceCache.Acquire("Global VFX/VFX_Item_Spawn_Poof");
                        actor.Transmogrify(transmogTarget, poof);
                        Log("ROSTER-TRANSMOGRIFY idx=" + i + " guid=" + guids[i] + " source=" + transmogSource
                            + " tc=" + EnemyRosterClock());
                    }
                    catch (Exception error)
                    {
                        Log("ROSTER-TRANSMOGRIFY idx=" + i + " guid=" + guids[i] + " failed="
                            + error.GetType().Name + ":" + error.Message);
                    }
                    AIActor replaced = EnemyRosterFindLive(room, guids[i], actor);
                    if (replaced != null) actor = replaced;
                }
                if (attachEachFrame) EnemyRosterAttachments(actor, guids[i], "host");
                // 记的是**这一具自己的** guid：transmog 之后房间里那一具已经是目标怪，源怪与目标怪
                // 必须分开记，否则同一个 guid 下会出现两具身份不同的实体，两端配对就错位了。
                if (formEachFrame) EnemyRosterFormSample(actor, EnemyRosterActorGuid(actor, guids[i]), "host",
                    i.ToString(CultureInfo.InvariantCulture));
                if (EnemyRosterPartWatch) EnemyRosterPartsSample(actor, guids[i], "host", -1);
                if (landed < steps && Time.realtimeSinceStartup >= started + entryDwell * (landed + 1) / (steps + 1))
                {
                    landed++;
                    EnemyRosterStep(actor, i, landed);
                }
                // #116 T-unjam：`unjam=<秒>` 到点用原生入口解除黑化，之后的产品镜像应当在一个
                // 0.5s tick 内把 shader 还原（`MirrorJammedShader` 的既有语义）。
                if (unjamAfter > 0f && !unjamLanded && Time.realtimeSinceStartup >= started + unjamAfter)
                {
                    unjamLanded = true;
                    try
                    {
                        string before = actor.IsBlackPhantom ? "1" : "0";
                        actor.UnbecomeBlackPhantom();
                        Log("ROSTER-UNJAM idx=" + i + " guid=" + guids[i] + " gate=ACCEPTED"
                            + " before=" + before + " after=" + (actor.IsBlackPhantom ? "1" : "0")
                            + " tc=" + EnemyRosterClock());
                    }
                    catch (Exception error)
                    {
                        Log("ROSTER-UNJAM idx=" + i + " guid=" + guids[i]
                            + " gate=INVALID:" + error.GetType().Name);
                    }
                }
                // #456：驻留走过 1/4 时施加一次原生 Stun，之后每帧读星环。
                if (stunDuration > 0f && !stunLanded && Time.realtimeSinceStartup >= started + entryDwell * 0.25f)
                {
                    stunLanded = true;
                    EnemyRosterStun(actor, i, stunDuration);
                }
                // #456 R1 的「真实命中」那一条：`stungun=<id>` 时改用玩家真的开枪打它，
                // 让原生 `Projectile.AppliesStun`（`decompiled/Projectile.cs:2474`）自己掷骰、
                // 自己调 `Stun`，夹具不碰概率也不碰计时器。环出现就停火，不追求打死。
                if (stunGunId > 0 && !stunShotDone && Time.realtimeSinceStartup >= started + entryDwell * 0.25f)
                {
                    yield return EnemyRosterStunShoot(actor, i, guids[i]);
                    stunShotDone = true;
                }
                if (stunDuration > 0f || stunLanded || stunGunId > 0)
                    EnemyRosterStunSample(actor, guids[i], i, "host");
                // 主机内那具副本本身：它和客机进程的副本是两张不同的表，加 `replica` 前缀避免混读。
                if (stunDuration > 0f || stunGunId > 0) EnemyRosterStunSampleReplica();
                if (greenFire && !greenShotDone
                    && Time.realtimeSinceStartup >= started + entryDwell * 0.25f)
                {
                    yield return EnemyRosterGreenFireShoot(actor, i, guids[i], greenDirect);
                    greenShotDone = true;
                }
                if (greenFire) EnemyRosterGreenFireSample(guids[i], i);
                if (greenFire) EnemyRosterGreenFireHost(actor, i);
                // #434：驻留 1/4 处开第一枪，之后每帧读两端的晶体集合。
                if (crystalGunId > 0 && !crystalShotDone
                    && Time.realtimeSinceStartup >= started + entryDwell * 0.25f)
                {
                    yield return EnemyRosterCrystalShoot(actor, i, guids[i], crystalGunId);
                    crystalShotDone = true;
                }
                if (crystalGunId > 0) EnemyRosterCrystalSampleHost(actor, guids[i], i);
                // `crystalheal`：**把敌人血量按回原生满血，只为不让它死**。
                // 为什么需要：Elimentaler 的奶酪在地面留 Goop，停火后敌人仍按 ~5.5/次 持续掉血
                //（`crystal434-r10` 实测 hp 74→68.5→63→48→42.5→34.5→19.5→11.5→0），
                // 血量归零会走 `GameActorCheeseEffect.OnActorPreDeath`（`:51-63`）那条
                // **死亡**路径清 `CheeseAmount` 并 `DestroyCrystals`——那是「死亡终态」，
                // 不是 R2 要的「自然解除」。抬血不改奶酪效果、不改晶体、不改任何原生路径，
                // 只是把这个变量隔离掉；本窗读数因此只回答「自然解除」，不回答伤害。
                if (crystalHeal && crystalShotDone && actor != null && actor.healthHaver != null)
                    actor.healthHaver.FullHeal();
                if (luteMode && !luteShotDone
                    && Time.realtimeSinceStartup >= started + entryDwell * 0.25f)
                {
                    EnemyRosterLuteShoot(actor, i, guids[i]);
                    luteShotDone = true;
                }
                if (luteMode && luteWalk && combatPlayer != null && actor != null)
                {
                    // 「随同伴移动」：让持琴的玩家真的走过去（原生 `ForceMoveToPoint`），
                    // Dog 的跟随行为会把标一起带走。目标点在玩家两侧交替，避免撞墙。
                    float now = Time.realtimeSinceStartup;
                    if (now >= luteNextPulseAt)
                    {
                        luteNextPulseAt = now + 2.0f;
                        luteWalkDir = -luteWalkDir;
                        Vector2 target = combatPlayer.CenterPosition + new Vector2(luteWalkDir * 3.5f, 0f);
                        try { combatPlayer.ForceMoveToPoint(target, 0f, 1.8f); }
                        catch (Exception error) { Log("ROSTER-LUTE walk-failed=" + error.GetType().Name); }
                    }
                }
                if (luteMode && lutePulse && Time.realtimeSinceStartup >= started + entryDwell * 0.30f)
                {
                    // 短按：扣→松→扣→松，每段 0.5 秒。测的是原生的
                    // `m_hasLuteBuff && !LuteCompanionBuffActive` 那条 else-if 能不能把标拆掉、
                    // 再开又建起来。
                    float now = Time.realtimeSinceStartup;
                    if (now >= luteNextPulseAt)
                    {
                        luteNextPulseAt = now + 0.5f;
                        lutePulseHeld = !lutePulseHeld;
                        CombatTrigger(lutePulseHeld);
                        Log("ROSTER-LUTE-PULSE held=" + (lutePulseHeld ? 1 : 0) + " tc=" + EnemyRosterClock());
                    }
                }
                if (luteMode && luteRetire && !luteRetired
                    && Time.realtimeSinceStartup >= started + entryDwell * 0.85f)
                {
                    luteRetired = true;
                    Log("ROSTER-LUTE-RETIRE dog=" + (luteCompanion != null ? luteCompanion.name : "-")
                        + " tc=" + EnemyRosterClock());
                    if (luteCompanion != null && luteCompanion.gameObject != null)
                        UnityEngine.Object.Destroy(luteCompanion.gameObject);
                }
                // 轮换窗口（`luteclient`）主机不持琴，但**要读产品建出来的客机代理**，
                // 所以采样条件不能只看 `luteMode`。
                if (luteMode || luteClientMode) EnemyRosterLuteSample(actor, i);
                // 驻留结束时松开扳机，让原生自己把头顶标拆掉（`m_hasLuteBuff` 那条 else-if）。
                // `luteretire` 窗口**不松扳机**：R2 要的是「标还亮着的时候同伴根没了」，
                // 若按常规在 75% 松手，等到 85% 销毁时标早被原生那条 else-if 收掉了，
                // 验的就变成「松手后消失」而不是「生灭后不残留」。
                if (luteMode && !lutePulse && !luteRetire
                    && Time.realtimeSinceStartup >= started + entryDwell * 0.75f)
                    CombatTrigger(false);
                if (knightMode && !knightSpawned
                    && Time.realtimeSinceStartup >= started + entryDwell * 0.15f)
                {
                    EnemyRosterKnightSpawn(combatPlayer);
                    knightSpawned = true;
                }
                if (knightMode && knightSpawned)
                {
                    EnemyRosterKnightWalk(combatPlayer, started, entryDwell);
                    // R2 的「生命周期」：驻留走到 85% 时把这一具同伴销毁（原生 `Object.Destroy`，
                    // 等价于它自己死亡/被丢弃后消失），之后继续采样，看观察端多久把代理退役。
                    // 夹具不写产品的任何退役状态。
                    if (knightRetire && !knightRetired
                        && Time.realtimeSinceStartup >= started + entryDwell * 0.85f)
                    {
                        knightRetired = true;
                        Log("ROSTER-KNIGHT-RETIRE name=" + (knightCompanion != null && knightCompanion.aiActor != null
                            ? knightCompanion.aiActor.name : "-") + " tc=" + EnemyRosterClock());
                        if (knightCompanion != null && knightCompanion.gameObject != null)
                            UnityEngine.Object.Destroy(knightCompanion.gameObject);
                    }
                    EnemyRosterKnightSample(i);
                }
                // 轮换窗口：主机不持君坎，只逐帧读产品为本端建出来的客机代理。
                if (knightClientMode) EnemyRosterKnightSample(i);
                if (rageMode)
                {
                    float elapsed = Time.realtimeSinceStartup - started;
                    // 让**使用者本人**（主机玩家）站到敌人 3~4 格内：`EnemyRosterWake` 已把
                    // `PlayerTarget` 设成本端 PrimaryPlayer，但玩家若还在房间另一头，
                    // GunNut 的远程行为没有视线/射程，Rage 就永远不触发。
                    // 用原生 `ForceMoveToPoint`（`decompiled/PlayerController.cs:7920`）走过去，
                    // 不传送、不关伤害。
                    if (!rageHidden && actor != null && combatPlayer != null)
                    {
                        Vector2 gap = actor.CenterPosition - combatPlayer.CenterPosition;
                        if (gap.sqrMagnitude > 16f)
                            combatPlayer.ForceMoveToPoint(actor.CenterPosition, 0f, 2.5f);
                    }
                    if (!rageApplied && elapsed >= entryDwell * 0.15f)
                    {
                        EnemyRosterRageApply(combatPlayer);
                        rageApplied = true;
                    }
                    // 隐藏**必须落在 Rage 生效期内**，否则验的是「Rage 自然到期→烟停」
                    // 而不是 R1 要的「身体隐藏→烟停」。原生 `RagePassiveItem.Duration`
                    // 只有 3 秒（`decompiled/RagePassiveItem.cs:6`；物品实例上是资源值），
                    // 固定按驻留百分比隐藏（上一版 55%）会等到 Rage 自己结束之后。
                    // 这里改成：**第一次读到 `m_isRaged=1`** 之后 0.6 秒隐藏。
                    bool rageNow = EnemyRosterRageFlag(combatPlayer);
                    if (rageNow && !rageFirstSeen.HasValue)
                        rageFirstSeen = Time.realtimeSinceStartup;
                    if (rageStealth && rageFirstSeen.HasValue && !rageHidden
                        && Time.realtimeSinceStartup >= rageFirstSeen.Value + 0.6f)
                    {
                        EnemyRosterRageStealth(combatPlayer);
                        rageHidden = true;
                    }
                    else if (!rageStealth && rageFirstSeen.HasValue && !rageHidden
                        && Time.realtimeSinceStartup >= rageFirstSeen.Value + 0.6f)
                    {
                        EnemyRosterRageHide(combatPlayer);
                        rageHidden = true;
                    }
                    if (rageApplied && !rageHidden && elapsed >= entryDwell * 0.90f)
                    {
                        // 兜底：整段没触发 Rage 时也要收尾，否则后面的清理拿不到隐藏后的读数。
                        if (rageStealth) EnemyRosterRageStealth(combatPlayer);
                        else EnemyRosterRageHide(combatPlayer);
                        rageHidden = true;
                    }
                    // 相位标签：`ragehide` 让 662 短于 Rage 时，662 自己会在 `HandleDuration` 末尾
                    // 把 `IsVisible` 设回 true（`decompiled/CheeseWheelItem.cs:83`）——恢复是原生做的，
                    // 夹具只按**玩家真实 IsVisible** 打标签，不自己写。
                    string ragePhase = !rageApplied ? "pre"
                        : !rageHidden ? "visible"
                        : rageStealth ? (combatPlayer != null && combatPlayer.IsStealthed ? "stealthed" : "stealth-lost")
                        : (combatPlayer != null && combatPlayer.IsVisible) ? "restored"
                        : "hidden";
                    if (rageApplied) EnemyRosterRageSample(ragePhase);
                }
                if (deathWatch != null) EnemyRosterDeathSample(deathWatch);
                if (poseRoots != null)
                    EnemyRosterRootPoseHost(poseRoots, actor, EnemyRosterActorGuid(actor, guids[i]));
                yield return null;
            }
            for (int g = 0; g < ghosted.Count; g++)
                if (ghosted[g] != null) ghosted[g].CollideWithOthers = true;
            if (unsealKill != null) unsealKill.enabled = true;
            Vector2 fire = Vector2.up;
            try
            {
                Vector2 line = actor.CenterPosition - player.CenterPosition;
                if (line.sqrMagnitude > 0.01f) fire = line.normalized;
            }
            catch (Exception) { fire = Vector2.up; }
            bool dead;
            if (shoot)
            {
                // 普通枪击终局（#154 基座拟态）：驻留之后、首枪之前先按同一具读 wire id（只读、不回写），
                // 再用调用方已经装备的原生 Mask_Gun 338 走路/瞄准/扣原生扳机，让死亡由正常枪击自然发生。
                EnemyRosterDeathOwner(actor, i, guids[i], "projectile");
                HealthHaver shootHealth = actor.healthHaver;
                int shotsBefore = combatShots, hitsBefore = combatHits;
                float shootStarted = Time.realtimeSinceStartup;
                float shootUntil = shootStarted + 30f;
                Log("ROSTER-SHOOT-BEGIN idx=" + i + " guid=" + guids[i]
                    + " gun=" + (combatPlayer == null || combatPlayer.CurrentGun == null
                        ? -1 : combatPlayer.CurrentGun.PickupObjectId)
                    + " shots=" + shotsBefore + " hits=" + hitsBefore
                    + " nativePreDeath=" + (deathWatch != null && deathWatch.preDeath ? 1 : 0)
                    + " deadline=30 tc=" + EnemyRosterClock());
                bool firstShot = false;
                while (Time.realtimeSinceStartup < shootUntil
                    && (shootHealth == null || !shootHealth.IsDead)
                    && (deathWatch == null || !deathWatch.preDeath))
                {
                    CombatTick("roster-shoot", actor.CenterPosition);
                    if (attachEachFrame) EnemyRosterAttachments(actor, guids[i], "host");
                    if (deathWatch != null) EnemyRosterDeathSample(deathWatch);
                    if (poseRoots != null)
                        EnemyRosterRootPoseHost(poseRoots, actor, EnemyRosterActorGuid(actor, guids[i]));
                    if (!firstShot && combatShots > shotsBefore)
                    {
                        firstShot = true;
                        Log("ROSTER-SHOOT-FIRST idx=" + i + " guid=" + guids[i]
                            + " shots=" + combatShots + " hits=" + combatHits
                            + " nativePreDeath=" + (deathWatch != null && deathWatch.preDeath ? 1 : 0)
                            + " tc=" + EnemyRosterClock());
                    }
                    yield return null;
                }
                // 只复位这一段自己写过的输入。ReleaseCombatInput 会把 combatActive 一起关掉，
                // 后续 shots/hits 与逐帧观察就停了，所以这里不调用它。
                CombatTrigger(false);
                if (combatPlayer != null)
                {
                    combatPlayer.forceAimPoint = null;
                    combatPlayer.usingForcedInput = false;
                    combatPlayer.forcedInput = Vector2.zero;
                }
                dead = (shootHealth != null && shootHealth.IsDead)
                    || (deathWatch != null && deathWatch.preDeath);
                Log("ROSTER-SHOOT-END idx=" + i + " guid=" + guids[i] + " dead=" + (dead ? 1 : 0)
                    + " shots=" + combatShots + " deltaShots=" + (combatShots - shotsBefore)
                    + " hits=" + combatHits + " deltaHits=" + (combatHits - hitsBefore)
                    + " nativePreDeath=" + (deathWatch != null && deathWatch.preDeath ? 1 : 0)
                    + " elapsed=" + (Time.realtimeSinceStartup - shootStarted).ToString("0.00", CultureInfo.InvariantCulture)
                    + " deadline=30 tc=" + EnemyRosterClock());
                if (dead) killed++;
                else
                {
                    Log("ROSTER-SHOOT-FAIL idx=" + i + " guid=" + guids[i]
                        + " reason=no-natural-death shots=" + combatShots + " hits=" + combatHits
                        + " deadline=30 tc=" + EnemyRosterClock());
                    throw new InvalidOperationException("Enemy roster: no natural death within 30 seconds");
                }
            }
            else
            {
                string destroy = EnemyRosterOptionText(options[i], "destroy");
                // #370 无剪辑终局：击杀那一刻**先**读产品自己给这一具分配的 wire id（只读、不回写），
                // 客机才能按同一个 id 把「主机这次死亡」与自己那具副本的 LIFE/GONE 绑在一起。
                // 读不到就是 -1：不按 GUID 猜、不拿同 GUID 的另一具顶替。
                EnemyRosterDeathOwner(actor, i, guids[i],
                    destroy != null && string.Equals(destroy, "erase", StringComparison.OrdinalIgnoreCase)
                        ? "erase" : "health");
                dead = destroy != null
                    ? EnemyRosterDestroy(actor, destroy, fire)
                    : EnemyRosterKill(actor, "etgm-roster-" + i, fire);
                if (dead) killed++;
            }
            if (deathWatch != null) EnemyRosterDeathEnd(deathWatch);
            Log("ROSTER-KILL idx=" + i + " guid=" + guids[i] + " tc=" + EnemyRosterClock() + " dead=" + (dead ? 1 : 0)
                + " dir=" + fire.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                + fire.y.ToString("0.00", CultureInfo.InvariantCulture));
            // #371：形态状态（0xD4）两端计数，按主机 ROSTER-KILL 窗口归到每个 GUID。
            Log("ROSTER-FORM idx=" + i + " guid=" + guids[i]
                + " sent=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyFormSent
                + " recv=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyFormReceived
                + " applied=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyFormApplied
                + " unknown=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyFormUnknown
                + " invalid=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyFormInvalid);
            // #370：同一具身体的碎片簇事实走既有 0x1B（#205），这里一并读两端计数，让一轮名单同时给出
            // 「附属物」与「碎片」两半的证据；两者都是产品自己的只读出口。
            Log("ROSTER-SHARD idx=" + i + " guid=" + guids[i]
                + " bursts=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxBurstsCaptured
                + " sent=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxRecordsSent
                + " recv=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxRecordsReceived
                + " replay=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplays
                + " missing=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplayMissing
                + " frameMax=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplayFrameMax);
            Log("ROSTER-DROP idx=" + i + " guid=" + guids[i] + " captured="
                + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropCaptured
                + " sent=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropSent
                + " recv=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropReceived
                + " replay=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropReplayed
                + " missing=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropMissing);
            if (shoot)
            {
                long shotTc = EnemyRosterClock();
                CaptureProbeScreenshot(Path.Combine(Path.Combine(output, "roster-death"),
                    guids[i] + "-" + role + "-predeath-tc" + shotTc + ".png"));
                Log("ROSTER-DEATH-SHOT role=" + role + " guid=" + guids[i] + " phase=predeath tc=" + shotTc);
            }
            bool deathShot = false;
            float post = Time.realtimeSinceStartup + EnemyRosterPostDeathSeconds;
            while (Time.realtimeSinceStartup < post)
            {
                if (!shoot) EnemyRosterKeepPlayersAlive();
                if (deathWatch != null) EnemyRosterDeathSample(deathWatch);
                if (poseRoots != null)
                    EnemyRosterRootPoseHost(poseRoots, actor, EnemyRosterActorGuid(actor, guids[i]));
                tk2dSpriteAnimator animator = shoot && actor != null ? actor.spriteAnimator : null;
                if (shoot && !deathShot && animator != null && animator.CurrentClip != null
                    && animator.CurrentClip.name == "die" && animator.CurrentFrame >= 3)
                {
                    long shotTc = EnemyRosterClock();
                    CaptureProbeScreenshot(Path.Combine(Path.Combine(output, "roster-death"),
                        guids[i] + "-" + role + "-die-tc" + shotTc + ".png"));
                    Log("ROSTER-DEATH-SHOT role=" + role + " guid=" + guids[i]
                        + " frame=" + animator.CurrentFrame + " tc=" + shotTc);
                    deathShot = true;
                }
                yield return null;
            }
            if (deathWatch != null) EnemyRosterDeathRetire(deathWatch);
            // 普通枪击模式不走任何强杀/擦除兜底：自然死亡没发生就已经 FAIL 并停止。
            if (!shoot)
            {
                int leftovers = EnemyRosterClearLeftovers(baseline, false);
                if (leftovers > 0)
                {
                    yield return new WaitForSeconds(0.75f);
                    int stubborn = EnemyRosterClearLeftovers(baseline, true);
                    erased += stubborn;
                    Log("ROSTER-CLEAR idx=" + i + " leftovers=" + leftovers + " erased=" + stubborn);
                    yield return new WaitForSeconds(0.25f);
                }
            }
            if (laneHome.HasValue) EnemyRosterWarp(player, laneHome.Value);
        }
        File.WriteAllText(donePath, "done");
        // rootpose：主机侧的槽表也必须收尾（否则没有 END 行，分析器无法区分窗口到期与漏观测）。
        if (poseRoots != null) EnemyRosterRootEnd(poseRoots);
        Log("ROSTER end role=A entries=" + guids.Count + " spawned=" + spawned + " missing=" + missing
            + " killed=" + killed + " erased=" + erased + " tc=" + EnemyRosterClock()
            // #370：死亡附属物事实通道的两端计数（产品自己的出口，只读）。
            + " dropCaptured=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropCaptured
            + " dropSent=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropSent
            + " dropRecv=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropReceived
            + " dropReplay=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropReplayed
            + " dropMissing=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropMissing
            + " dropDropped=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropDropped
            + " dropInvalid=" + EtgMultiplayer.EtgMultiplayerPlugin.DeathDropInvalid
            + " shardBursts=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxBurstsCaptured
            + " shardSent=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxRecordsSent
            + " shardRecv=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxRecordsReceived
            + " shardReplay=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplays
            + " shardMissing=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplayMissing
            + " shardFrameMax=" + EtgMultiplayer.EtgMultiplayerPlugin.ShardFxReplayFrameMax
            // #372：敌人脚本直调音效的本端计数。两窗对比时用同一行，不单开采样点。
            + " scriptAudioCaptured=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyScriptAudioCaptured
            + " scriptAudioSkipped=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyScriptAudioSkipped
            + " scriptAudioById=" + EtgMultiplayer.EtgMultiplayerPlugin.EnemyScriptAudioPerId);
    }

    // Deterministic ring around the room centre, at least ~3 units from every local player, snapped to
    // the nearest native floor cell that fits the prefab's clearance.
    private static Vector2 EnemyRosterSpawnPoint(RoomHandler room, PlayerController player, int index, AIActor prefab)
    {
        Vector2 center = room.area.UnitCenter;
        float angle = index * 137.5f * Mathf.Deg2Rad;
        Vector2 wanted = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * EnemyRosterSpawnRadius;
        if (player != null && (wanted - player.CenterPosition).sqrMagnitude < 9f)
            wanted = center - (player.CenterPosition - center).normalized * EnemyRosterSpawnRadius;
        IntVector2? cell = null;
        try { cell = room.GetNearestAvailableCell(wanted, prefab.Clearance, CellTypes.FLOOR); }
        catch (Exception) { cell = null; }
        return cell.HasValue ? cell.Value.ToCenterVector2() : wanted;
    }

    private void EnemyRosterWake(AIActor actor, PlayerController player, int index)
    {
        try
        {
            if (!actor.HasBeenEngaged) actor.HasBeenEngaged = true;
            actor.PlayerTarget = player;
            if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = true;
            if (actor.aiShooter != null) actor.aiShooter.enabled = true;
            if (actor.bulletBank != null) actor.bulletBank.enabled = true;
        }
        catch (Exception error)
        {
            Log("ROSTER-WAKE idx=" + index + " failed " + error.GetType().Name);
        }
    }

    // #202/#371 phantom=1：**只**给票面点名的两具钥匙/Chance 子弹在 role A 上请求原生黑化。
    // 位置纪律：调用点在 `AIActor.Spawn` 返回之后、`EnemyRosterWake` 之前，任何 `yield` 之前，
    // 所以没有「早期截图先看到未黑化」的窗口。
    // 只有第三段吻合时才写：`nativeForceBlackPhantom=true` 写的是原生 `AIActor.ForceBlackPhantom`
    // （本就不支持随机掷，不是「已黑化」——真正的黑化发生在原生 `Start` 读它的时候，由新原生
    // phantom=1 + 产品 JAMMED 回执确认；静态顺序不算通过）。
    // curse=N：把玩家诅咒设成 N（**在 Spawn 之前**），让任意敌人走原生黑化掷骰。
    // 只做这一件事：不写 ForceBlackPhantom、不调 BecomeBlackPhantom、不改概率。
    private void EnemyRosterCurseRequest(string options, int index, string guid)
    {
        string request = EnemyRosterOptionText(options, "curse");
        if (string.IsNullOrEmpty(request)) return;
        float value;
        if (!float.TryParse(request, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || value < 0f || value > 20f)
        {
            Log("ROSTER-CURSE idx=" + index + " guid=" + guid + " gate=INVALID:value:" + request);
            return;
        }
        if (role != "A")
        {
            Log("ROSTER-CURSE idx=" + index + " guid=" + guid + " gate=UNSUPPORTED:role");
            return;
        }
        PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
        if (player == null || player.stats == null)
        {
            Log("ROSTER-CURSE idx=" + index + " guid=" + guid + " gate=INVALID:no-player");
            return;
        }
        try
        {
            player.stats.SetBaseStatValue(PlayerStats.StatType.Curse, value, player);
            player.stats.RecalculateStats(player, true, true);
            Log("ROSTER-CURSE idx=" + index + " guid=" + guid + " gate=ACCEPTED req=" + value.ToString("0.00", CultureInfo.InvariantCulture)
                + " now=" + player.stats.GetStatValue(PlayerStats.StatType.Curse).ToString("0.00", CultureInfo.InvariantCulture)
                + " total=" + PlayerStats.GetTotalCurse() + " tc=" + EnemyRosterClock());
        }
        catch (Exception error)
        {
            Log("ROSTER-CURSE idx=" + index + " guid=" + guid + " gate=INVALID:" + error.GetType().Name);
        }
    }

    // 不调用 `BecomeBlackPhantom`/`Check` 一类入口、不碰 `m_championType`、不改概率/种子；绝不向
    // role B 下发；非目标 GUID 一律 `UNSUPPORTED` 并且一个字段都不改。
    // curse=N 的事后读数：掷骰是原生做的，夹具只如实回报这一具最终有没有黑化。
    private void EnemyRosterCurseReport(AIActor actor, int index, string guid)
    {
        if (actor == null) return;
        try
        {
            Log("ROSTER-CURSE-RESULT idx=" + index + " guid=" + guid
                + " isBoss=" + (actor.healthHaver != null && actor.healthHaver.IsBoss ? 1 : 0)
                + " blackPhantom=" + (actor.IsBlackPhantom ? 1 : 0)
                + " force=" + (actor.ForceBlackPhantom ? 1 : 0)
                + " total=" + PlayerStats.GetTotalCurse() + " tc=" + EnemyRosterClock());
        }
        catch (Exception error)
        {
            Log("ROSTER-CURSE-RESULT idx=" + index + " guid=" + guid + " gate=INVALID:" + error.GetType().Name);
        }
    }

    // `phantom=force`：让判据**可复现**，而不是靠重跑等掷骰。
    //
    // 两条走过的弯路，都实测证伪了：
    //   ① 写 Spawn 之后的实例（`_318jam4`）：`after=1` 但 `blackPhantom=0` ——
    //      掷骰在 `AIActor.Start()` 里早就跑完了。
    //   ② 写 Spawn 之前的 **prefab**（`_318jam5`）：`prefab before=0 after=1`，但生成的实例
    //      仍 `force=0 blackPhantom=0` —— `AIActor.Spawn` 走
    //      `DungeonPlaceableUtility.InstantiateDungeonPlaceable`（`decompiled/AIActor.cs:829`）
    //      **克隆** 一份，prefab 上的字段不会带过去。
    //
    // 所以只能调原生自己的公开入口 `AIActor.BecomeBlackPhantom()`（`decompiled/AIActor.cs:1903`）——
    // 那正是 `CheckForBlackPhantomness` 在掷中时调用的同一个方法（`:1896-1898`），
    // 不是夹具另写一套黑化。它幂等（`if (IsBlackPhantom) return;`）。
    // 未请求时一个字节都不写。
    private void EnemyRosterPhantomForceApply(AIActor actor, string options, int index, string guid)
    {
        if (EnemyRosterOptionText(options, "phantom") != "force" || actor == null) return;
        if (role != "A")
        {
            Log("PHANTOM-FORCE-APPLY idx=" + index + " guid=" + guid + " gate=UNSUPPORTED:role");
            return;
        }
        try
        {
            string before = actor.IsBlackPhantom ? "1" : "0";
            actor.BecomeBlackPhantom();
            Log("PHANTOM-FORCE-APPLY idx=" + index + " guid=" + guid + " gate=ACCEPTED"
                + " before=" + before + " after=" + (actor.IsBlackPhantom ? "1" : "0")
                + " prefab=" + actor.name + " tc=" + EnemyRosterClock());
        }
        catch (Exception error)
        {
            Log("PHANTOM-FORCE-APPLY idx=" + index + " guid=" + guid
                + " gate=INVALID:" + error.GetType().Name);
        }
    }

    // 未请求时这里一个字节都不写（连日志都没有），旧名单输出不变；也绝不清自然黑化（不写 false）。
    private void EnemyRosterPhantomRequest(AIActor actor, string guid, string options, int index, string where)
    {
        string request = EnemyRosterOptionText(options, "phantom");
        if (string.IsNullOrEmpty(request) || actor == null) return;
        bool known = request == "1" || request == "force";
        string gate = "-";
        string before = "-", after = "-", actualGuid = "-";
        bool acceptable = false;
        int instance = -1;
        try
        {
            instance = actor.GetInstanceID();
            if (!known)
            {
                gate = "INVALID";
            }
            else if (role != "A")
            {
                gate = "UNSUPPORTED:role";
            }
            else if (request != "1" && request != "force"
                && !string.Equals(guid, EnemyRosterKeybulletGuidA, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(guid, EnemyRosterKeybulletGuidB, StringComparison.OrdinalIgnoreCase))
            {
                // 默认 `phantom=1` 仍只放行原来那两个 Keybullet GUID（旧名单输出保持不变）。
                // 显式写 `phantom=force` 才允许任意 GUID —— 用于 #318 的「合法强制黑化」取证：
                // `AIActor.ForceBlackPhantom` 不是夹具发明的开关，原生自己有五处会置它
                // （LichIntroDoer.cs:33、Projectile.cs:1482、SpawningProjectile.cs:44、
                // SummonEnemyBehavior.cs:227、SpawnEnemyOnDeath.cs:136），
                // 且 `AIActor.cs:1896` 就是拿它和随机掷并列判定的。
                gate = "UNSUPPORTED:guid";
            }
            else
            {
                actualGuid = actor.EnemyGuid;
                if (!string.Equals(actualGuid, guid, StringComparison.OrdinalIgnoreCase))
                {
                    gate = "UNSUPPORTED:actor-guid";
                }
                else
                {
                    try { before = actor.ForceBlackPhantom ? "1" : "0"; }
                    catch (Exception) { gate = "INVALID:read-force"; }
                    bool healthy = false;
                    try
                    {
                        HealthHaver health = actor.healthHaver;
                        healthy = health != null && !health.IsDead;
                    }
                    catch (Exception) { gate = "INVALID:read-health"; }
                    bool usable = actor.IsNormalEnemy && actor.CompanionOwner == null && !actor.PreventBlackPhantom;
                    if (gate == "-" && !healthy) gate = "REJECTED:not-healthy";
                    else if (gate == "-" && !usable) gate = "REJECTED:gate";
                    else if (gate == "-") acceptable = true;
                }
            }
            if (acceptable)
            {
                try
                {
                    actor.ForceBlackPhantom = true;
                    after = actor.ForceBlackPhantom ? "1" : "0";
                    gate = after == "1" ? "ACCEPTED" : "REJECTED:no-effect";
                }
                catch (Exception error)
                {
                    gate = "INVALID:write-force:" + error.GetType().Name;
                }
            }
        }
        catch (Exception error)
        {
            gate = "INVALID:" + error.GetType().Name;
        }
        Log("PHANTOM-REQUEST role=" + role + " guid=" + guid + " inst=" + instance + " where=" + where
            + " req=" + request + " gate=" + gate + " before=" + before + " after=" + after
            + " actorGuid=" + EnemyRosterKeybulletText(actualGuid, 32) + " tc=" + EnemyRosterClock());
    }

    // 两个相邻地板格上方都必须是墙；不满足就拒绝，不能退回房中间触发原生错误。
    private IntVector2? EnemyRosterWallCell(RoomHandler room, PlayerController player, int index)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        IntVector2? best = null;
        float distance = float.MaxValue;
        for (int y = 0; y < room.area.dimensions.y; y++)
            for (int x = 0; x + 1 < room.area.dimensions.x; x++)
            {
                IntVector2 cell = room.area.basePosition + new IntVector2(x, y);
                IntVector2 right = cell + IntVector2.Right;
                if (!data.CheckInBoundsAndValid(cell) || !data.CheckInBoundsAndValid(right)
                    || !data.CheckInBoundsAndValid(cell + IntVector2.Up)
                    || !data.CheckInBoundsAndValid(right + IntVector2.Up)) continue;
                if (data[cell].type != CellType.FLOOR || data[right].type != CellType.FLOOR
                    || !data.isWall(cell + IntVector2.Up) || !data.isWall(right + IntVector2.Up)) continue;
                float candidate = (cell.ToCenterVector2() - player.CenterPosition).sqrMagnitude;
                if (candidate < distance) { best = cell; distance = candidate; }
            }
        Log("ROSTER-WALL idx=" + index + " cell=" + (best.HasValue ? best.Value.ToString() : "none")
            + " northWallPair=" + (best.HasValue ? 1 : 0) + " tc=" + EnemyRosterClock());
        return best;
    }

    // 原生边界回归：完成回调立即重播同一 Once，主机采样看不到短暂的 Playing=0。
    private IEnumerator EnemyRosterReplay(AIActor actor, int index, string clipName)
    {
        tk2dSpriteAnimator selected = null;
        tk2dSpriteAnimationClip clip = null;
        foreach (tk2dSpriteAnimator animator in actor.GetComponentsInChildren<tk2dSpriteAnimator>(true))
        {
            if (animator.transform == actor.transform) continue;
            tk2dSpriteAnimationClip found = animator.GetClipByName(clipName);
            if (found == null || found.frames == null || found.frames.Length < 2 || found.fps <= 0f
                || found.wrapMode != tk2dSpriteAnimationClip.WrapMode.Once) continue;
            selected = animator;
            clip = found;
            break;
        }
        if (selected == null)
        {
            Log("ROSTER-REPLAY-MISS idx=" + index + " clip=" + clipName + " reason=no-once-child");
            yield break;
        }
        AIAnimator[] controllers = actor.GetComponentsInChildren<AIAnimator>(true);
        bool[] enabled = new bool[controllers.Length];
        bool specEnabled = actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled;
        bool animatorEnabled = selected.enabled;
        Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> completed = selected.AnimationCompleted;
        int cycles = 0;
        try
        {
            if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
            for (int i = 0; i < controllers.Length; i++) { enabled[i] = controllers[i].enabled; controllers[i].enabled = false; }
            selected.enabled = true;
            selected.deferNextStartClip = true;
            selected.AnimationCompleted = delegate(tk2dSpriteAnimator animator, tk2dSpriteAnimationClip ended)
            {
                if (ended != clip) return;
                cycles++;
                Log("ROSTER-REPLAY-CYCLE idx=" + index + " cycle=" + cycles + " clip=" + clipName
                    + " tc=" + EnemyRosterClock());
                if (cycles < 3) { animator.Stop(); animator.Play(clip, 0f, 0f, true); }
            };
            selected.Stop();
            selected.Resume();
            selected.Play(clip, 0f, 0f, true);
            Log("ROSTER-REPLAY-BEGIN idx=" + index + " clip=" + clipName + " frames=" + clip.frames.Length
                + " fps=" + clip.fps.ToString("0.0", CultureInfo.InvariantCulture) + " tc=" + EnemyRosterClock());
            float until = Time.realtimeSinceStartup + 3f * (clip.frames.Length / clip.fps + 1f) + 2f;
            while (selected != null && cycles < 3 && Time.realtimeSinceStartup < until)
            {
                EnemyRosterKeepPlayersAlive();
                yield return null;
            }
            Log("ROSTER-REPLAY-END idx=" + index + " cycles=" + cycles + " tc=" + EnemyRosterClock());
        }
        finally
        {
            if (selected != null) { selected.AnimationCompleted = completed; selected.enabled = animatorEnabled; }
            for (int i = 0; i < controllers.Length; i++) if (controllers[i] != null) controllers[i].enabled = enabled[i];
            if (actor != null && actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = specEnabled;
        }
    }

    private const float EnemyRosterSideDistance = 6f;

    // ghost: every host-side player body and companion body that collides with other rigidbodies stops doing
    // so for the dwell. Returns exactly the bodies it turned off, so only those are turned back on; the log
    // gives each companion's offset from the host player.
    private List<SpeculativeRigidbody> EnemyRosterGhost(PlayerController host, int index)
    {
        List<SpeculativeRigidbody> bodies = new List<SpeculativeRigidbody>();
        string offsets = "";
        GameManager manager = GameManager.Instance;
        PlayerController[] players = manager != null && manager.AllPlayers != null
            ? manager.AllPlayers : new PlayerController[] { host };
        for (int p = 0; p < players.Length; p++)
        {
            PlayerController candidate = players[p];
            if (candidate == null) continue;
            EnemyRosterGhostBody(candidate.specRigidbody, bodies);
            if (candidate.companions == null) continue;
            for (int c = 0; c < candidate.companions.Count; c++)
            {
                AIActor companion = candidate.companions[c];
                if (companion == null || !EnemyRosterGhostBody(companion.specRigidbody, bodies)) continue;
                Vector2 offset = companion.CenterPosition - host.CenterPosition;
                offsets += (offsets.Length > 0 ? ";" : "") + offset.x.ToString("0.00", CultureInfo.InvariantCulture)
                    + "," + offset.y.ToString("0.00", CultureInfo.InvariantCulture);
            }
        }
        Log("ROSTER-GHOST idx=" + index + " bodies=" + bodies.Count + " companions=" + (offsets.Length > 0 ? offsets : "-"));
        return bodies;
    }

    private static bool EnemyRosterGhostBody(SpeculativeRigidbody body, List<SpeculativeRigidbody> bodies)
    {
        if (body == null || !body.CollideWithOthers) return false;
        body.CollideWithOthers = false;
        bodies.Add(body);
        return true;
    }

    private const float EnemyRosterLaneReach = 8f;
    private static readonly float[] EnemyRosterLaneWidth = { -0.9f, 0f, 0.9f };

    // lane: in #368 passes 2 and 3 every vertical cube charge through the entrance start point stopped on a
    // rigidbody instead of a wall (pass 4 probed that column: a Candle 2.9 units up, and the remote player's
    // EtgmTarget proxy overlapping it), while the horizontal ones reached the walls. This moves the host player (with
    // its followers) to the nearest column of its own row whose rays up and down, cast with the enemy
    // collider's mask over a cube's width, end on the tilemap at least EnemyRosterLaneReach away over floor
    // cells only. Logs what the start column hit; returns where the player stood, or null when it stayed.
    private Vector2? EnemyRosterLane(RoomHandler room, PlayerController player, int index)
    {
        Vector2 start = player.CenterPosition;
        string here;
        if (EnemyRosterLaneClear(start, out here))
        {
            Log("ROSTER-LANE idx=" + index + " stay " + here);
            return null;
        }
        for (int step = 1; step <= room.area.dimensions.x; step++)
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector2 candidate = new Vector2(Mathf.Floor(start.x) + 0.5f + sign * step, start.y);
                string detail;
                if (!EnemyRosterLaneClear(candidate, out detail)) continue;
                EnemyRosterWarp(player, candidate);
                Log("ROSTER-LANE idx=" + index + " here " + here + " moved=" + EnemyRosterVec(candidate) + " " + detail);
                return start;
            }
        }
        Log("ROSTER-LANE idx=" + index + " here " + here + " moved=none");
        return null;
    }

    private static void EnemyRosterWarp(PlayerController player, Vector2 center)
    {
        Vector2 offset = player.transform.position.XY() - player.CenterPosition;
        player.WarpToPoint(center + offset, false, true);
    }

    private static string EnemyRosterVec(Vector2 value)
    {
        return value.x.ToString("0.00", CultureInfo.InvariantCulture) + "," + value.y.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static bool EnemyRosterLaneClear(Vector2 center, out string detail)
    {
        float up = float.MaxValue, down = float.MaxValue;
        string upHit = "-", downHit = "-";
        for (int i = 0; i < EnemyRosterLaneWidth.Length; i++)
        {
            Vector2 origin = center + new Vector2(EnemyRosterLaneWidth[i], 0f);
            string what;
            float distance = EnemyRosterLaneRay(origin, Vector2.up, out what);
            if (distance < up) { up = distance; upHit = what; }
            distance = EnemyRosterLaneRay(origin, -Vector2.up, out what);
            if (distance < down) { down = distance; downHit = what; }
        }
        detail = "up=" + up.ToString("0.0", CultureInfo.InvariantCulture) + ":" + upHit
            + " down=" + down.ToString("0.0", CultureInfo.InvariantCulture) + ":" + downHit;
        return up >= EnemyRosterLaneReach && down >= EnemyRosterLaneReach && upHit == "tile" && downHit == "tile";
    }

    // Distance to the first thing an enemy collider would stop on along the ray: "tile", a rigidbody's
    // name, "none", or the first non-floor cell before the hit ("cell<TYPE>"; charges also stop at pits).
    private static float EnemyRosterLaneRay(Vector2 origin, Vector2 direction, out string what)
    {
        const float range = 40f;
        RaycastResult result;
        bool hit = PhysicsEngine.Instance.Raycast(origin, direction, range, out result, true, true,
            CollisionLayerMatrix.GetMask(CollisionLayer.EnemyCollider), null, false, EnemyRosterLaneExcluded, null);
        float distance = hit && result != null ? result.Distance : range;
        what = !hit || result == null ? "none" : result.SpeculativeRigidbody == null ? "tile" : result.SpeculativeRigidbody.name;
        if (result != null) RaycastResult.Pool.Free(ref result);
        DungeonData data = GameManager.Instance.Dungeon.data;
        for (float s = 0.5f; s < distance - 0.5f; s += 0.5f)
        {
            IntVector2 cell = (origin + direction * s).ToIntVector2(VectorConversions.Floor);
            bool valid = data.CheckInBoundsAndValid(cell);
            if (!valid || data[cell].type != CellType.FLOOR)
            {
                what = "cell" + (valid ? data[cell].type.ToString() : "-");
                return s;
            }
        }
        return distance;
    }

    private static bool EnemyRosterLaneExcluded(SpeculativeRigidbody body)
    {
        return body.GetComponent<PlayerController>() != null
            || (body.aiActor != null && body.aiActor.CompanionOwner != null);
    }

    // ---------------------------------------------------------------------------------------
    // observation=death (#370): the host-side facts the umbrella's shared criterion needs and the
    // product's own counters cannot give.
    //
    // 票面共同判据：「客机在主机 `OnPreDeath` 后 30 帧/500 ms 内进入脱落阶段」。产品自己的
    // `[death-drop]`/`[shard]` 行只证明「捕获→重放」这一段（实测 0–16 ms），回答不了
    // 「原生的死亡链到底在哪一帧把附属物甩出来」。本观察器逐帧只读这三件事：
    //   * 这一具的 `HealthHaver` 什么时候翻成 IsDead、`OnPreDeath` 委托在哪一帧被调用（宿主侧事实时点）；
    //   * 根 `tk2dSpriteAnimator` 的 clip/帧号/Playing 在哪一帧变了（死亡剪辑真的播到了第几帧）；
    //   * 它的 `OnDeathBehavior` 组件各自是什么 deathType、要等哪个事件名，以及这一具自己的动画库里
    //     到底有没有一帧带着那个事件名（`DeathAnimTrigger` 的原生触发前提）。
    // 它对产品只做两件事：读公开字段，往 `HealthHaver.OnPreDeath` 上**加**一个只记时标的委托（原生
    // 自己的订阅不变），退出时把它摘掉。不改死亡链、不发包、不碰产品状态。
    private sealed class EnemyRosterDeathDeath
    {
        public int index;
        public AIActor actor;
        public HealthHaver health;
        public tk2dSpriteAnimator animator;
        public Action<Vector2> preDeathHook;
        public bool preDeath;
        public int preDeathFrame = -1;
        public float preDeathAt = -1f;
        public uint preDeathClock;
        public int lines;
        public int drops;
        public string lastState = "-";
        public float started;
        public bool retired;
        public int deadFrame = -1;
        public float deadAt = -1f;
        public int maxFrame = -1;
        public string deathClip = "-";
        public string components = "-";
        public string library = "-";
        // root（#370 判据第 1 条）：客机副本本身的根 clip/帧。票面要求「客机在主机进入该相位后
        // 30 帧/500 ms 内对应 clip 名一致，frame 差不超过 2」——子动画通道（#369）与碎片通道（0x1B）
        // 都不能回答这一条，只有客机副本根动画器的实际读数能。只在客机侧打开（`root` 选项），
        // 主机侧本来就有 `ROSTER-DEATH-STATE` 的根读数。
        public string guid = "-";
        public string lastRoot = "-";
    }

    private EnemyRosterDeathDeath EnemyRosterDeathBegin(AIActor actor, int index, string options)
    {
        if (actor == null || actor.healthHaver == null) return null;
        EnemyRosterDeathDeath watch = new EnemyRosterDeathDeath();
        watch.index = index;
        watch.actor = actor;
        watch.health = actor.healthHaver;
        watch.animator = actor.spriteAnimator;
        try { watch.guid = actor.EnemyGuid ?? "-"; } catch (Exception) { watch.guid = "-"; }
        watch.started = Time.realtimeSinceStartup;
        string wanted = EnemyRosterOptionText(options, "death");
        if (string.IsNullOrEmpty(wanted) || wanted == "1") wanted = "shards";
        // 组件与它们的触发条件：这是「原生到底等什么」的唯一来源，从资源里读、不猜。
        System.Text.StringBuilder comps = new System.Text.StringBuilder();
        OnDeathBehavior[] behaviours = null;
        try { behaviours = actor.GetComponentsInChildren<OnDeathBehavior>(true); }
        catch (Exception) { behaviours = null; }
        if (behaviours != null)
        {
            for (int b = 0; b < behaviours.Length; b++)
            {
                OnDeathBehavior behaviour = behaviours[b];
                if (behaviour == null) continue;
                if (comps.Length > 0) comps.Append('|');
                comps.Append(behaviour.GetType().Name);
                comps.Append(":deathType=").Append((int)behaviour.deathType);
                comps.Append(":trigger=").Append(string.IsNullOrEmpty(behaviour.triggerName) ? "-" : behaviour.triggerName);
                comps.Append(":delay=").Append(behaviour.preDeathDelay.ToString("0.00", CultureInfo.InvariantCulture));
            }
        }
        watch.components = comps.Length > 0 ? comps.ToString() : "none";
        // 这一具自己的动画库里，哪些剪辑在第几帧带着那个事件名（`DeathAnimTrigger` 的前提）。
        string found = "-";
        tk2dSpriteAnimation library = null;
        try { library = watch.animator == null ? null : watch.animator.Library; }
        catch (Exception) { library = null; }
        int clipCount = 0;
        if (library != null && library.clips != null)
        {
            clipCount = library.clips.Length;
            System.Text.StringBuilder hits = new System.Text.StringBuilder();
            for (int c = 0; c < library.clips.Length; c++)
            {
                tk2dSpriteAnimationClip clip = library.clips[c];
                if (clip == null || clip.frames == null) continue;
                for (int f = 0; f < clip.frames.Length; f++)
                {
                    tk2dSpriteAnimationFrame frame = clip.frames[f];
                    if (frame == null || !frame.triggerEvent) continue;
                    if (!string.Equals(frame.eventInfo, wanted, StringComparison.Ordinal)) continue;
                    if (hits.Length > 0) hits.Append(',');
                    hits.Append(clip.name).Append('@').Append(f);
                }
            }
            found = hits.Length > 0 ? hits.ToString() : "none";
        }
        watch.library = "event=" + wanted + " clips(" + clipCount + ")=" + found;
        // 只加一个记时标的委托；原生自己的订阅与顺序不变。
        watch.preDeathHook = delegate(Vector2 ignored)
        {
            if (watch.preDeath) return;
            watch.preDeath = true;
            watch.preDeathFrame = Time.frameCount;
            watch.preDeathAt = Time.realtimeSinceStartup;
            watch.preDeathClock = EnemyRosterClock();
            EnemyRosterDeathLine(watch, "ROSTER-DEATH-PREDEATH", "native=1");
        };
        try { watch.health.OnPreDeath += watch.preDeathHook; }
        catch (Exception) { watch.preDeathHook = null; }
        Log("ROSTER-DEATH-BEGIN idx=" + index + " name=" + actor.name
            + " hp=" + watch.health.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
            + " dead=" + (watch.health.IsDead ? 1 : 0)
            + " animator=" + (watch.animator != null ? 1 : 0)
            + " components=" + watch.components + " library=" + watch.library
            + " tc=" + EnemyRosterClock());
        return watch;
    }

    // #370 判据第 1 条的客机侧读数：客机副本**自己的**根 `tk2dSpriteAnimator` 逐帧（只在值变化时）
    // 写一行。为什么必须自己采：产品 0x10 只把它应用进副本，没有逐帧只读出口；子动画通道（#369）
    // 明确只覆盖「根以外」的子动画器，票面又禁止拿它们或根通道自述来代替这一条。这里只读
    // `enemyStates` 里的 `actor`，不调用任何产品方法，不改副本的 clip/帧。
    private sealed class EnemyRosterRootSlot
    {
        public string key;
        public string tag;
        public string last = "-";
        public int lines;
        public float lastCapLog = -1f;
    }

    private sealed class EnemyRosterRoot
    {
        public string guid;
        public string label;
        public int maxLines;
        public int spawns;
        public readonly Dictionary<string, EnemyRosterRootSlot> slots = new Dictionary<string, EnemyRosterRootSlot>();
    }

    // #370 无剪辑终局：客机每一具副本的**只读生命周期** watch。为什么必须另加一条：`ROSTER-ROOT-STATE`
    // 只在 clip/frame/playing/animatorOn/spriteOn 变化时写一行，actor 消失时没有任何终点行 ——
    // 「最后一行还是 idle」既不是销毁证明，也不是停止绘制的证明。
    // 绑定身份是 native instance id + 缓存的 actor 引用（同一具在 `enemyStates` 与 `AllEnemies`
    // 两个来源里只算一具，换成 `obj=` 来源不会另起一具）；产品 wire id 在真的从产品表读到的那一帧补上。
    // 离开两个容器之后继续轮询**缓存的引用**：容器缺项不是销毁。只有 Unity 自己的销毁判据
    //（`(UnityEngine.Object)actor == null` 或 `actor.gameObject == null`）才写一次 `ROSTER-ROOT-GONE`。
    // 注意：native instance id 是**本进程内**的，两端不能互相比较，配对只按 wireId。
    private sealed class EnemyRosterRootLife
    {
        public string guid;
        public string label;
        public string key;
        public int instance;
        public AIActor actor;
        public int wireId = -1;
        public long polls;
        public long firstTc = -1;
        public long lastAliveTc = -1;
        public long lastDrawnTc = -1;
        public bool gone, deathShot;
    }

    // 只在本次名单运行内有效（`EnemyRosterRootBegin` 清空）。不进产品、不写产品字段。
    private readonly Dictionary<int, EnemyRosterRootLife> enemyRosterRootLives =
        new Dictionary<int, EnemyRosterRootLife>();

    private Dictionary<string, EnemyRosterRoot> EnemyRosterRootBegin(List<string> guids, List<string> labels)
    {
        Dictionary<string, EnemyRosterRoot> roots = new Dictionary<string, EnemyRosterRoot>();
        enemyRosterRootLives.Clear();
        for (int i = 0; i < guids.Count; i++)
        {
            if (roots.ContainsKey(guids[i])) continue;
            EnemyRosterRoot root = new EnemyRosterRoot();
            root.guid = guids[i];
            root.label = i < labels.Count ? labels[i] : "-";
            root.maxLines = EnemyRosterRootLineMax;
            roots[guids[i]] = root;
        }
        Log("ROSTER-ROOT-BEGIN role=" + role + " entries=" + roots.Count + " tc=" + EnemyRosterClock());
        return roots;
    }

    // 客机副本根动画器的逐变化只读采样。两个来源分开记（`live=1` 产品表里的复制体、`corpse=1`
    // 已经离开产品表但还在播死亡剪辑的那具），因为产品在终态时会把副本从 `enemyStates` 里摘掉、
    // 之后才销毁 —— 只看表结构性看不到死亡剪辑。预算按**来源**分，同 GUID 的既有场景复制体
    // 不能把这一具的读数挤掉（native-370q 实测过这一种）。
    // rootpose：`live=1` 这一路把同一个 `EnemyState` 交给 Emit（rootpose 关着时 Emit 不读它），
    // 所以 sampleSeq/net/lastPacket/lastPoseAt 与 clip/帧出自同一次轮询，不另开采样点。
    private void EnemyRosterRootSample(Dictionary<string, EnemyRosterRoot> roots, float until, bool lifeWatch)
    {
        if (roots == null || roots.Count == 0 || Time.realtimeSinceStartup > until) return;
        IDictionary states = null;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { states = null; }
        if (states == null)
        {
            // 旧行为：产品表读不到就这一帧什么都不写。生命周期 watch 仍要轮询缓存引用，
            // 否则一次瞬时读失败会被误读成「观测提前结束」。
            if (lifeWatch) EnemyRosterRootLifePoll();
            return;
        }
        HashSet<int> live = new HashSet<int>();
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = null;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { actor = null; }
            if (actor == null) continue;
            // 副本的 guid：先读产品自己那张表里的身份（`EnemyState.guid`，正是它用来挑 prefab 的那一个），
            // 再退回 actor 自己的。两者都不猜：都没有就直接跳过，不按顺序顶替。
            string guid = null;
            try { guid = Member<string>(entry.Value, "guid"); }
            catch (Exception) { guid = null; }
            if (string.IsNullOrEmpty(guid))
            {
                try { guid = actor.EnemyGuid; }
                catch (Exception) { guid = null; }
            }
            if (string.IsNullOrEmpty(guid)) continue;
            // 形态采样按**这一具自己的** guid 记，不看它是否在名单里：`transmog` 的源怪不在名单上，
            // 但两端都必须有它的读数，否则「变形有没有同步」这件事根本无从比较。
            if (EnemyRosterFormWatch) EnemyRosterFormSample(actor, guid, role, "id=" + unchecked((ushort)(int)entry.Key));
            // #318 parts：只在显式开了 `parts` 的名单上写行（名单里其它具不受影响）。
            if (EnemyRosterPartWatch && roots.ContainsKey(guid))
                EnemyRosterPartsSample(actor, guid, role, unchecked((ushort)(int)entry.Key));
            if (!roots.ContainsKey(guid)) continue;
            live.Add(actor.GetInstanceID());
            // 生命周期 watch 与 root 的 `id=` 来源是同一具：同一个 native instance 只登记一次。
            if (lifeWatch)
                EnemyRosterRootLifeTouch(roots[guid], guid, "id=" + unchecked((ushort)(int)entry.Key), actor,
                    unchecked((ushort)(int)entry.Key));
            EnemyRosterRootEmit(roots[guid], guid, "id=" + unchecked((ushort)(int)entry.Key), "live=1", actor,
                entry.Value, true);
        }
        try
        {
            foreach (AIActor actor in StaticReferenceManager.AllEnemies)
            {
                if (actor == null || live.Contains(actor.GetInstanceID())) continue;
                string guid = null;
                try { guid = actor.EnemyGuid; }
                catch (Exception) { guid = null; }
                if (string.IsNullOrEmpty(guid)) continue;
                if (EnemyRosterFormWatch) EnemyRosterFormSample(actor, guid, role, "obj=" + actor.GetInstanceID());
                if (!roots.ContainsKey(guid)) continue;
                if (lifeWatch)
                    EnemyRosterRootLifeTouch(roots[guid], guid, "obj=" + actor.GetInstanceID(), actor, -1);
                EnemyRosterRootEmit(roots[guid], guid, "obj=" + actor.GetInstanceID(), "live=0", actor, null, true);
            }
        }
        catch (Exception) { }
        // 缓存引用的逐帧轮询：这一具即使已经离开 `enemyStates` 与 `AllEnemies`，也继续读它自己的
        // Unity 对象；容器缺项不是销毁证明。只在真的失效那一刻写一行 GONE（不每帧刷日志）。
        if (lifeWatch) EnemyRosterRootLifePoll();
    }

    // 生命周期登记：native instance id 是键，缓存的 actor 引用是身份。同一个 GUID 的既有怪（另一个
    // instance）不会顶替这一具；`obj=` 来源先看到、随后才在产品表里拿到 wire id 的情形补一条 LIFE-BIND。
    private void EnemyRosterRootLifeTouch(EnemyRosterRoot root, string guid, string key, AIActor actor, int wireId)
    {
        if (actor == null) return;
        int instance = actor.GetInstanceID();
        EnemyRosterRootLife life;
        if (enemyRosterRootLives.TryGetValue(instance, out life)
            && (life.gone || ReferenceEquals(life.actor, actor)))
        {
            // 同一个 instance id 上换成另一具对象：
            //  * 旧对象还没消失 ⇒ 不拿它顶替已绑定的那一具（actor 引用不变，也不改 guid/key）；
            //  * 旧对象已写过 GONE ⇒ Unity 复用了这个 id 给新的一具，重新登记（旧的对象已经不在了，
            //    它的终点行已经落盘；不重登记就会把新的一具永远漏在 watch 之外）。
            if (!ReferenceEquals(life.actor, actor) && life.gone)
                enemyRosterRootLives.Remove(instance);
            else
            {
                if (wireId < 0 || life.wireId >= 0) return;
                life.wireId = wireId;
                Log("ROSTER-ROOT-LIFE-BIND role=" + role + " guid=" + guid + " label=" + root.label
                    + " key=" + key + " wireId=" + wireId + " instance=" + instance
                    + " tc=" + EnemyRosterClock());
                return;
            }
        }
        if (!enemyRosterRootLives.ContainsKey(instance))
        {
            life = new EnemyRosterRootLife();
            life.guid = guid;
            life.label = root.label;
            life.key = key;
            life.instance = instance;
            life.actor = actor;
            life.wireId = wireId;
            life.firstTc = EnemyRosterClock();
            enemyRosterRootLives[instance] = life;
            Log("ROSTER-ROOT-LIFE role=" + role + " guid=" + guid + " label=" + root.label + " key=" + key
                + " wireId=" + wireId + " instance=" + instance + " tc=" + life.firstTc);
        }
    }

    // Unity 自己的销毁判据。**不是** `ReferenceEquals`：托管包装在 native 对象销毁后仍非 null，
    // 只有 `UnityEngine.Object` 的 `== null` / `gameObject == null`（或它自己抛出的
    // `MissingReferenceException`，那正是「对象已不存在」的同一事实）才证明实际对象失效。
    private static bool EnemyRosterRootUnityAlive(AIActor actor)
    {
        if (actor == null) return false;
        try { return actor.gameObject != null; }
        catch (MissingReferenceException) { return false; }
        catch (Exception) { return true; }
    }

    private static bool EnemyRosterRootDrawn(AIActor actor)
    {
        try
        {
            if (actor.sprite == null || actor.sprite.renderer == null) return false;
            return actor.sprite.renderer.enabled && actor.sprite.gameObject.activeInHierarchy;
        }
        catch (Exception) { return false; }
    }

    // rootpose（#369）：主机侧对**自己生成的这一具**取样，只复用 `EnemyRosterRootEmit` 的既有行格式。
    // 在产品表里就带同一 `EnemyState`（`id=` 键、`live=1`），离开表就写 `obj=`/`live=0` 与 `state=missing`。
    private void EnemyRosterRootPoseHost(Dictionary<string, EnemyRosterRoot> roots, AIActor actor, string guid)
    {
        EnemyRosterRoot root;
        if (actor == null || !roots.TryGetValue(guid, out root)) return;
        object state = null;
        string key = "obj=" + actor.GetInstanceID();
        string tag = "live=0";
        IDictionary states = null;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { states = null; }
        if (states != null)
            foreach (DictionaryEntry entry in states)
            {
                AIActor owner = null;
                try { owner = Member<AIActor>(entry.Value, "actor"); }
                catch (Exception) { owner = null; }
                if (owner == null || !ReferenceEquals(owner, actor)) continue;
                state = entry.Value;
                key = "id=" + unchecked((ushort)(int)entry.Key);
                tag = "live=1";
                break;
            }
        EnemyRosterRootEmit(root, guid, key, tag, actor, state, false);
    }

    // #182 粒子-身体相对位移量具（只读）。
    //
    // PowderSkull 族那套 vfx 粒子上有一个 `PowderSkullParticleController`，它的 `LateUpdate`
    // 把这一帧的身体位移 × VelocityFraction 加到已有粒子上（`decompiled/PowderSkullParticleController.cs:35-52`）。
    // 复制体的 MonoBehaviour 禁用循环会把它关掉，于是客机粒子照旧自模拟、却不再跟身体走。
    // 要判定这件事，需要的正是「粒子相对身体的位移」：两端都在 `rootpose` 行尾追加这一个值。
    //
    // 取前 `EnemyRosterParticleSampleCap` 个**活粒子**的世界坐标均值，减去身体位置。
    // 只读 `ParticleSystem.GetParticles`，不写回、不调用任何产品方法、不改任何状态。
    private const int EnemyRosterParticleSampleCap = 64;
    private ParticleSystem.Particle[] enemyRosterParticleBuffer;

    private string EnemyRosterParticleOffset(AIActor actor)
    {
        ParticleSystem system = null;
        try { system = actor.GetComponentInChildren<ParticleSystem>(); }
        catch (Exception) { system = null; }
        if (system == null) return " particles=none";
        // 粒子系统名与它的 simulationSpace 一起记：两端拿到的若不是同一套，读数就没有可比性。
        string id = system.gameObject != null ? system.gameObject.name : "?";
        bool world = system.main.simulationSpace == ParticleSystemSimulationSpace.World;
        if (!system.isPlaying) return " particles=idle ps=" + id + " world=" + (world ? 1 : 0);
        int capacity;
        try { capacity = Mathf.Min(system.maxParticles, EnemyRosterParticleSampleCap); }
        catch (Exception) { return " particles=none"; }
        if (capacity <= 0) return " particles=none";
        if (enemyRosterParticleBuffer == null || enemyRosterParticleBuffer.Length < capacity)
            enemyRosterParticleBuffer = new ParticleSystem.Particle[capacity];
        int count;
        try { count = system.GetParticles(enemyRosterParticleBuffer); }
        catch (Exception) { return " particles=none"; }
        if (count > capacity) count = capacity;
        if (count <= 0) return " particles=0 ps=" + id + " world=" + (world ? 1 : 0);
        Transform space = world ? null : system.transform;
        Vector3 sum = Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            Vector3 p = enemyRosterParticleBuffer[i].position;
            sum += space == null ? p : space.TransformPoint(p);
        }
        Vector3 mean = sum / count;
        Vector3 body = actor.transform.position;
        // #182 最后一个未排除的假设：`PowderSkullParticleController.LateUpdate` 每帧把
        // `body_delta × VelocityFraction` 加到**已有**粒子上，而粒子是 `simulationSpace=World`、
        // 各自在不同帧生成。于是同一时刻两端即使身体轨迹完全一致，粒子群体也可能处在不同的
        // 累加阶段——若真是这个原因，客机的逐粒子年龄/剩余寿命分布会与主机不同。
        // 只多读两个每粒子字段（age/lifetime，本就随 GetParticles 一起回来），不额外调用。
        float ageSum = 0f, lifeSum = 0f;
        float speedSum = 0f;
        int ageCount = 0;
        for (int i = 0; i < count; i++)
        {
            ParticleSystem.Particle particle = enemyRosterParticleBuffer[i];
            if (particle.remainingLifetime <= 0f) continue;
            float life = Mathf.Max(particle.startLifetime, 0.0001f);
            ageSum += life - particle.remainingLifetime;
            lifeSum += life;
            // #182 下一个候选：粒子系统 `simulationSpace=World`，两端各自自模拟；
            // 若客机的世界速度分布与主机不同，粒子会各自散开而不是跟着身体——
            // 那正是「pdx 散布大但仍跟着走」的样子。`velocity` 本就随 GetParticles 回来。
            speedSum += particle.velocity.magnitude;
            ageCount++;
        }
        string ageText = ageCount == 0 ? "-"
            : (ageSum / ageCount).ToString("0.000", CultureInfo.InvariantCulture) + "/"
              + (lifeSum / ageCount).ToString("0.000", CultureInfo.InvariantCulture);
        string speedText = ageCount == 0 ? "-"
            : (speedSum / ageCount).ToString("0.000", CultureInfo.InvariantCulture);
        // #182：豁免是否真的生效。`PowderSkullParticleController` 是那套粒子跟随身体的唯一来源，
        // 复制体禁用循环里给它放了行，这里读它自己的 enabled —— 没有这个字段，
        // pdx 的改善就无法与「组件到底开没开」对上号。
        int pc = -1;
        float pcFraction = float.NaN;
        try
        {
            PowderSkullParticleController controller = actor.GetComponentInChildren<PowderSkullParticleController>();
            if (controller != null)
            {
                pc = controller.enabled ? 1 : 0;
                // 全 bundle 有 4 个该组件，VelocityFraction 各不相同（0.97 / 0.60 / 0.90 / 0.20）。
                // 两端若不是同一个值，pdx 的差值就不能归给「跟不跟身体」。
                pcFraction = controller.VelocityFraction;
            }
        }
        catch (Exception) { }
        return " particles=" + count + " ps=" + id + " world=" + (world ? 1 : 0) + " pc=" + pc
            + " vf=" + (float.IsNaN(pcFraction) ? "-" : pcFraction.ToString("0.00", CultureInfo.InvariantCulture))
            + " pdx=" + (mean.x - body.x).ToString("0.000", CultureInfo.InvariantCulture)
            + " pdy=" + (mean.y - body.y).ToString("0.000", CultureInfo.InvariantCulture)
            + " page=" + ageText + " pvel=" + speedText
            + EnemyRosterPlayoutDelay(actor);
    }

    // #182：播放缓冲（`PlayoutClock`）延迟 —— 用来把「缓冲滞后」与「粒子没跟身体」区分开。
    //
    // 归属先查清楚再读：`playoutClock` 是 **`Peer`** 的字段
    // （`src/EtgMultiplayerMod.cs:402`，class Peer 起于 :286），不是 `EnemyState` 的。
    // 早先这里反射读 `EnemyState.playoutClock` ⇒ `AccessTools.Field` 抛异常 ⇒ 被空 catch 吞掉
    // ⇒ `po=` 一次都没打出来。这不是「该敌人不经过播放缓冲」，是**读错了对象**。
    //
    // 另：`Started` / `Delay` 在 `EtgMultiplayerPlayout.cs:36,38` 是**属性**，不是字段，
    // 所以不能用本文件那个按 `AccessTools.Field` 实现的 `Member<T>` —— 那会再抛一次。
    // 这里直接用 `GetProperty`。敌人的位移由 0x10 采样经 `InterpEnemyHistory` 驱动，
    // 本来就不走 playoutClock，所以这一列记的是「本端对远端玩家的播放延迟」。
    private string EnemyRosterPlayoutDelay(AIActor actor)
    {
        if (role != "B" || actor == null) return " po=n/a";
        try
        {
            IDictionary peers = Field<IDictionary>("peers");
            if (peers == null || peers.Count == 0) return " po=n/a";
            foreach (DictionaryEntry entry in peers)
            {
                if (entry.Value == null) continue;
                object clock = entry.Value.GetType().GetField("playoutClock",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(entry.Value);
                if (clock == null) continue;
                Type type = clock.GetType();
                if (!(bool)type.GetProperty("Started").GetValue(clock, null)) continue;
                float delay = Convert.ToSingle(type.GetProperty("Delay").GetValue(clock, null),
                    CultureInfo.InvariantCulture);
                return " po=" + Mathf.RoundToInt(delay * 1000f);
            }
        }
        catch (Exception) { return " po=error"; }
        return " po=n/a";
    }

    private void EnemyRosterRootLifePoll()
    {
        if (enemyRosterRootLives.Count == 0) return;
        foreach (KeyValuePair<int, EnemyRosterRootLife> pair in enemyRosterRootLives)
        {
            EnemyRosterRootLife life = pair.Value;
            if (life.gone) continue;
            life.polls++;
            // 一次 poll 就是一次**采样事务**：时标只取一次，lastAlive/lastDrawn/GONE.tc 共用它。
            // 之前每次各调一次 `EnemyRosterClock()`（`Environment.TickCount`，约 15.6 ms 一跳），
            // 同一次采样里跨过跳变就会合法地写出 lastDrawnTc > lastAliveTc，而分析器按字段门拒绝。
            // 绑定成同一个 sampleTc 之后，这一对字段不会再因为时钟边界互相矛盾。
            long sampleTc = EnemyRosterClock();
            if (EnemyRosterRootUnityAlive(life.actor))
            {
                life.lastAliveTc = sampleTc;
                if (EnemyRosterRootDrawn(life.actor)) life.lastDrawnTc = sampleTc;
                continue;
            }
            life.gone = true;
            Log("ROSTER-ROOT-GONE role=" + role + " guid=" + life.guid + " label=" + life.label
                + " key=" + life.key + " wireId=" + life.wireId + " instance=" + life.instance
                + " tc=" + sampleTc + " lastAliveTc=" + life.lastAliveTc
                + " lastDrawnTc=" + life.lastDrawnTc + " polls=" + life.polls);
        }
    }

    private void EnemyRosterRootEmit(EnemyRosterRoot root, string guid, string key, string tag, AIActor actor,
        object state, bool attachments)
    {
        // 主机侧的 rootpose 取样不重复走挂点清点（那条路已在驻留/枪击循环里按 guid 采过），
        // 客机既有的 `root` 路径保持原样。
        if (attachments) EnemyRosterAttachments(actor, guid, key);
        EnemyRosterRootSlot slot;
        if (!root.slots.TryGetValue(key, out slot))
        {
            slot = new EnemyRosterRootSlot();
            slot.key = key;
            slot.tag = tag;
            root.slots[key] = slot;
            root.spawns++;
        }
        if (slot.lines >= root.maxLines) return;
        tk2dSpriteAnimator animator = actor.spriteAnimator;
        tk2dSpriteAnimationClip clip = animator != null ? animator.CurrentClip : null;
        string name = clip != null ? clip.name : "-";
        int frame = clip != null ? animator.CurrentFrame : -1;
        bool playing = clip != null && animator.Playing;
        bool animatorOn = animator != null && animator.enabled;
        bool spriteOn = actor.sprite != null && actor.sprite.renderer != null
            && actor.sprite.renderer.enabled && actor.sprite.gameObject.activeInHierarchy;
        string stateKey = name + "/" + frame + "/" + (playing ? 1 : 0) + "/" + (animatorOn ? 1 : 0)
            + "/" + (spriteOn ? 1 : 0);
        // rootpose：这一具**实际身体**的 transform XYZ / 当前血量 / IsDead；它**还在产品 enemyStates 表里**时
        // 再加同一 `EnemyState` 的缓存记录（sampleSeq/net/lastPacket/lastPoseAt —— 最后一次施加的姿态序号与
        // 到达时间，不是实际 wire TX/RX 回执，也不是「已写进 transform」的证明）。不在表里或字段读失败就只写
        // `state=missing`：不补 0、不拿缓存引用当销毁。全部只读字段，不调用产品方法。
        // 去重键只追加**真实** state 序号与死亡位（离散事实）；逐帧位置绝不进键，否则 3000 行预算会被
        // 浮点抖动耗尽。未开 rootpose 时键与旧实现逐字相同。
        string pose = "", stateSeg = "", stateSlot = stateKey;
        if (EnemyRosterRootPoseWatch)
        {
            HealthHaver health = actor.healthHaver;
            Vector3 at = actor.transform.position;
            pose = " xyz=" + at.x.ToString("0.000", CultureInfo.InvariantCulture) + ","
                + at.y.ToString("0.000", CultureInfo.InvariantCulture) + ","
                + at.z.ToString("0.000", CultureInfo.InvariantCulture)
                + " hp=" + (health != null ? health.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture) : "-")
                + " dead=" + (health != null && health.IsDead ? 1 : 0)
                + EnemyRosterParticleOffset(actor);
            string seq = "missing";
            if (state == null) stateSeg = " state=missing";
            else
            {
                try
                {
                    Vector3 net = Member<Vector3>(state, "net");
                    seq = Member<uint>(state, "sampleSeq").ToString(CultureInfo.InvariantCulture);
                    stateSeg = " state=1 sampleSeq=" + seq
                        + " net=" + net.x.ToString("0.000", CultureInfo.InvariantCulture) + ","
                        + net.y.ToString("0.000", CultureInfo.InvariantCulture) + ","
                        + net.z.ToString("0.000", CultureInfo.InvariantCulture)
                        + " lastPacket=" + Member<float>(state, "lastPacket").ToString("0.000", CultureInfo.InvariantCulture)
                        + " lastPoseAt=" + Member<float>(state, "lastPoseAt").ToString("0.000", CultureInfo.InvariantCulture);
                }
                catch (Exception) { seq = "missing"; stateSeg = " state=missing"; }
            }
            stateSlot = stateKey + "/" + seq + "/" + (health != null && health.IsDead ? 1 : 0);
        }
        if (stateSlot == slot.last) return;
        slot.last = stateSlot;
        if (slot.lines >= root.maxLines)
        {
            if (Time.realtimeSinceStartup - slot.lastCapLog >= 1f)
            {
                slot.lastCapLog = Time.realtimeSinceStartup;
                Log("ROSTER-ROOT-CAP guid=" + guid + " label=" + root.label + " key=" + key
                    + " lines=" + slot.lines);
            }
            return;
        }
        slot.lines++;
        // 只在**尾部**追加 `instance=`：原有字段顺序与含义一个不动（既有根分析器 regex 保持可匹配），
        // 这一项只是把「这一行是哪一具 native 对象」写下来，好与同轮的 GONE/LIFE-END 对上；rootpose 段再往后。
        Log("ROSTER-ROOT-STATE role=" + role + " guid=" + guid + " label=" + root.label
            + " " + key + " " + tag + " frame=" + Time.frameCount + " tc=" + EnemyRosterClock()
            + " clip=" + name + " frameIndex=" + frame + " playing=" + (playing ? 1 : 0)
            + " animEnabled=" + (animatorOn ? 1 : 0) + " spriteEnabled=" + (spriteOn ? 1 : 0)
            + " instance=" + actor.GetInstanceID() + pose + stateSeg);
    }

    // #369 判据第 2 条点名的那几类「挂点」子物体（`GunHandController`、手、枪、debris 源）不是动画器，
    // 通用子动画通道按定义不覆盖它们。这里只读地把这一具身上的挂点子物体列一次（每个实体只列一次），
    // 让「客机有没有同一个节点」这件事有读数据可对，不需要靠肉眼比截图。
    // 不调用任何产品方法，不创建、不移动、不启用任何对象。
    // 同一具的挂点状态会变（主机在交战时才把 `GunHandController` 的手节点激活、`Start` 才会造枪），
    // 所以按「状态串变了才再记一行」去重，而不是每具只记一次 —— 只记一次会把「那一刻还没造」误读成「永远没有」。
    private readonly Dictionary<long, string> enemyRosterAttachLogged =
        new Dictionary<long, string>();

    // #371 形态可观测面：两端都逐变化记一行 `ROSTER-FORM-US role=? guid=? key=? tc=?`，字段全是原生**只读**
    // 读出来的东西（控制器状态值 + 画面上真的能看到的那些位）。0xD4 只证明「状态值到达并应用」，证明不了
    // 「客机画出来的形态和主机一样」——CoalGuy 的火、T-Bulon 的 goop 半径、GripMaster 的血量与不可见位
    // 都是状态值之外的可见事实，所以这一条必须由夹具自己在两端各读一份。
    private readonly Dictionary<long, string> enemyRosterFormLogged = new Dictionary<long, string>();

    private static readonly FieldInfo EnemyRosterBloodbulonState =
        typeof(BloodbulonController).GetField("m_state", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo EnemyRosterBloodbulonTransitioning =
        typeof(BloodbulonController).GetField("m_isTransitioning", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo EnemyRosterTBulonState =
        typeof(TBulonController).GetField("m_state", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo EnemyRosterShelletonState =
        typeof(ShelletonRespawnController).GetField("m_state", BindingFlags.Instance | BindingFlags.NonPublic);
    // `endform` 用：原生只在 `Start()` 掷中之后置的这一位（`GripMasterController.cs:72`）。
    private static readonly FieldInfo EnemyRosterGripMasterShouldBecomeEnemy =
        typeof(GripMasterController).GetField("m_shouldBecomeEnemy",
            BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo EnemyRosterGripMasterEnemy =
        typeof(GripMasterController).GetField("m_isEnemy", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo EnemyRosterTransformState =
        typeof(TransformBehavior).GetField("m_state", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo EnemyRosterKeybulletState =
        typeof(KeybulletFleeBehavior).GetField("m_state", BindingFlags.Instance | BindingFlags.NonPublic);

    // `AIShooter` 的私有 `m_attachedHands`（原生 `decompile/AIShooter.cs:73`）。只读，失败返回 null。
    private static readonly FieldInfo EnemyRosterShooterHands =
        typeof(AIShooter).GetField("m_attachedHands", BindingFlags.Instance | BindingFlags.NonPublic);

    private static List<PlayerHandController> AiShooterHands(AIShooter shooter)
    {
        if (shooter == null || EnemyRosterShooterHands == null) return null;
        try { return EnemyRosterShooterHands.GetValue(shooter) as List<PlayerHandController>; }
        catch (Exception) { return null; }
    }

    private void EnemyRosterAttachments(AIActor actor, string guid, string key)
    {
        if (actor == null || actor.gameObject == null) return;
        long stamp = ((long)actor.gameObject.GetInstanceID() << 8) ^ (uint)key.GetHashCode();
        System.Text.StringBuilder line = new System.Text.StringBuilder();
        // 本体是否画着：枪/手是挂在身体上的，身体不画时「手节点开着」并不等于画面上有东西
        //（墙拟态隐藏态就是这样：`BecomeMimic` 之前 `ToggleRenderers(false)`）。两端同一口径。
        bool bodyDrawn = false;
        try
        {
            bodyDrawn = actor.sprite != null && actor.sprite.renderer != null
                && actor.sprite.renderer.enabled && actor.sprite.gameObject.activeInHierarchy;
        }
        catch (Exception) { bodyDrawn = false; }
        line.Append("body=").Append(bodyDrawn ? 1 : 0);
        try
        {
            // `AIShooter` 玩家的枪/手不叫 `GunHandController`：原生 `AIShooter.Start` 自己造
            // （`decompiled/AIShooter.cs` 的 `m_attachedHands` + `CurrentGun`）。票面点名的
            // `GunHandController` 只覆盖拟态一族；普通带枪小怪要另一条读数，否则「枪/手在不在画」
            // 在票面三具之外的对照里是空的（`-370ap` 实测：四具只有 `shadow:` 一段）。
            AIShooter shooter = null;
            try { shooter = actor.aiShooter; } catch (Exception) { shooter = null; }
            if (shooter != null)
            {
                Gun gun = null;
                try { gun = shooter.CurrentGun; } catch (Exception) { gun = null; }
                int attached = 0, drawn = 0;
                try
                {
                    List<PlayerHandController> shooterHands = AiShooterHands(shooter);
                    if (shooterHands != null)
                        for (int h = 0; h < shooterHands.Count; h++)
                        {
                            PlayerHandController hc = shooterHands[h];
                            if (hc == null || hc.renderer == null) continue;
                            attached++;
                            if (hc.renderer.enabled && hc.gameObject.activeInHierarchy
                                && bodyDrawn) drawn++;
                        }
                }
                catch (Exception) { }
                tk2dBaseSprite gunSprite = null;
                try { gunSprite = gun != null ? gun.GetSprite() : null; } catch (Exception) { }
                line.Append(line.Length == 0 ? "" : "|")
                    .Append("shooter:gun=").Append(gun != null ? 1 : 0)
                    .Append(":gunDrawn=").Append(gunSprite != null && gunSprite.renderer != null
                        && gunSprite.renderer.enabled && gunSprite.gameObject.activeInHierarchy
                        && bodyDrawn ? 1 : 0)
                    .Append(":handObj=").Append(attached)
                    .Append(":handDrawn=").Append(drawn);
            }
            GunHandController[] hands = actor.GetComponentsInChildren<GunHandController>(true);
            for (int i = 0; i < hands.Length && i < 8; i++)
            {
                GunHandController hand = hands[i];
                if (hand == null) continue;
                Transform gun = hand.transform.Find("gun");
                int kids = gun != null ? gun.childCount : 0;
                string names = "";
                for (int k = 0; k < kids && k < 4; k++)
                    names += (k == 0 ? "" : ",") + gun.GetChild(k).name;
                // 枪的**实际可见性**（`Gun.ToggleRenderers` 写的就是这个 renderer）与「手」的实体：
                // 原生 `GunHandController.Start` 在 `handObject` 上 `Instantiate` 出一具
                // `PlayerHandController` 挂在这一层下面（decompiled/GunHandController.cs 的
                // `AttachNewHandToTransform`），它才是画面上的那只手。两者都只读。
                string gunDrawn = "-";
                tk2dBaseSprite gunSprite = null;
                try
                {
                    Gun model = gun != null ? gun.GetComponentInChildren<Gun>(true) : null;
                    gunSprite = model != null ? model.GetSprite() : null;
                    gunDrawn = gunSprite != null && gunSprite.renderer != null
                        ? (gunSprite.renderer.enabled && gunSprite.gameObject.activeInHierarchy ? "1" : "0")
                        : "-";
                }
                catch (Exception) { gunDrawn = "-"; }
                PlayerHandController[] handsOnNode = hand.GetComponentsInChildren<PlayerHandController>(true);
                int handDrawn = 0;
                // 与 `gunDrawn` 同一口径：**画在屏幕上**才算（renderer 开着但节点没激活 = 看不见）。
                for (int h = 0; h < handsOnNode.Length; h++)
                    if (handsOnNode[h] != null && handsOnNode[h].renderer != null
                        && handsOnNode[h].renderer.enabled
                        && handsOnNode[h].gameObject.activeInHierarchy) handDrawn++;
                line.Append(line.Length == 0 ? "" : "|")
                    .Append(EnemyRosterNodePath(actor, hand.transform))
                    .Append(":active=").Append(hand.gameObject.activeInHierarchy ? 1 : 0)
                    .Append(":enabled=").Append(hand.enabled ? 1 : 0)
                    .Append(":gun=").Append(gun != null ? 1 : 0)
                    .Append(":gunKids=").Append(kids)
                    .Append(":gunNames=").Append(names.Length == 0 ? "-" : names)
                    .Append(":gunDrawn=").Append(gunDrawn)
                    .Append(":handObj=").Append(handsOnNode.Length)
                    .Append(":handDrawn=").Append(handDrawn);
            }
            // 票面还点名了 `BulletLimbController` / `BodyPartController` 当「触发点」（#159/#167/#183/#186）。
            // 它们不是动画器，通用通道也不覆盖；这里只记「这一具在这一层节点上有没有这个组件」。
            BulletLimbController[] limbs = actor.GetComponentsInChildren<BulletLimbController>(true);
            for (int i = 0; i < limbs.Length && i < 8; i++)
            {
                if (limbs[i] == null) continue;
                line.Append(line.Length == 0 ? "" : "|")
                    .Append(EnemyRosterNodePath(actor, limbs[i].transform))
                    .Append(":limb=1:enabled=").Append(limbs[i].enabled ? 1 : 0)
                    .Append(":active=").Append(limbs[i].gameObject.activeInHierarchy ? 1 : 0);
            }
            BodyPartController[] parts = actor.GetComponentsInChildren<BodyPartController>(true);
            for (int i = 0; i < parts.Length && i < 8; i++)
            {
                if (parts[i] == null) continue;
                line.Append(line.Length == 0 ? "" : "|")
                    .Append(EnemyRosterNodePath(actor, parts[i].transform))
                    .Append(":bodyPart=1:enabled=").Append(parts[i].enabled ? 1 : 0)
                    .Append(":active=").Append(parts[i].gameObject.activeInHierarchy ? 1 : 0);
            }
            // #148 票面第 3 个子物体是 `Mimic_Green/shadow`:`tk2dSprite`（**不是**动画器）。它不是
            // `GunHandController`，也不在 0xD2 的覆盖面里：产品走的是敌人姿态快照里的 `shadowSprite`
            // 那一位（`ApplyReplicaShadowSprite`）。两端都记这一具**实际**的影子里是哪张图，才有可对读数。
            GameObject shadowGo = actor.ShadowObject;
            if (shadowGo != null)
            {
                tk2dSprite shadowSprite = shadowGo.GetComponent<tk2dSprite>();
                if (shadowSprite == null) shadowSprite = shadowGo.GetComponentInChildren<tk2dSprite>(true);
                line.Append(line.Length == 0 ? "" : "|")
                    .Append("shadow:active=").Append(shadowGo.activeInHierarchy ? 1 : 0)
                    .Append(":name=").Append(shadowGo.name)
                    .Append(":sid=").Append(shadowSprite != null ? shadowSprite.spriteId : -1)
                    .Append(":drawn=").Append(shadowSprite != null && shadowSprite.renderer != null
                        && shadowSprite.renderer.enabled && shadowGo.activeInHierarchy ? 1 : 0);
            }
            ExplosionDebrisLauncher[] launchers = actor.GetComponentsInChildren<ExplosionDebrisLauncher>(true);
            for (int i = 0; i < launchers.Length && i < 4; i++)
            {
                ExplosionDebrisLauncher launcher = launchers[i];
                if (launcher == null) continue;
                int sources = launcher.debrisSources == null ? 0 : launcher.debrisSources.Length;
                string first = sources > 0 && launcher.debrisSources[0] != null
                    && launcher.debrisSources[0].gameObject != null ? launcher.debrisSources[0].gameObject.name : "-";
                line.Append(line.Length == 0 ? "" : "|")
                    .Append(EnemyRosterNodePath(actor, launcher.transform))
                    .Append(":launcher=1:sources=").Append(sources)
                    .Append(":first=").Append(first)
                    .Append(":event=").Append(launcher.LaunchOnAnimationEvent ? 1 : 0)
                    .Append(":death=").Append(launcher.LaunchOnActorDeath ? 1 : 0)
                    .Append(":preDeath=").Append(launcher.LaunchOnActorPreDeath ? 1 : 0);
            }
        }
        catch (Exception error)
        {
            line.Append("error=").Append(error.GetType().Name);
        }
        string text = line.Length == 0 ? "none" : line.ToString();
        string previous;
        if (enemyRosterAttachLogged.TryGetValue(stamp, out previous) && previous == text) return;
        if (enemyRosterAttachLogged.Count > 512) return;
        enemyRosterAttachLogged[stamp] = text;
        Log("ROSTER-ATTACH role=" + role + " guid=" + guid + " key=" + key
            + " tc=" + EnemyRosterClock() + " nodes=" + text);
    }

    // #318 `jammed-replica-body-parts` 量具（只读）：本端「这一具的身体节段精灵」各自用的 shader 名。
    //   * 主机：`BashelliskHeadController.Body`（原生节段，`AIActor.UpdateBlackPhantomShaders` 直接换它们的材质）；
    //   * 客机：产品按 0xAC 建的 `EtgmBossPart_*` 视图（不在 `healthHaver.bodySprites` 里，
    //     产品的 `JAMMED-BODY` 探针看不到，所以必须由夹具自己读）。
    // 两端读同一个字段（`sharedMaterial.shader.name`）才有可比性；**只用 `sharedMaterial`**——
    // `.material` 会实例化材质，那就是改产品，读数会污染被观测对象。
    // 每一项是 `画着没有:shader 名`。只报 shader 名不够：票面要的是「不是占位、不是静默不画」，
    // 而换对了材质但 renderer 关着的节段在画面上一片都没有 —— 这两件事必须在同一行里分开写。
    // 值串不变不写行；未开 `parts` 时两端一个字节都不写。
    private void EnemyRosterPartsSample(AIActor actor, string guid, string who, int wireId)
    {
        if (!EnemyRosterPartWatch || actor == null || actor.gameObject == null) return;
        System.Text.StringBuilder line = new System.Text.StringBuilder();
        line.Append("phantom=").Append(actor.IsBlackPhantom ? 1 : 0);
        int count = 0;
        if (role == "A")
        {
            // 主机：先读**原生自己的那一张表** `healthHaver.bodySprites` —— `UpdateBlackPhantomShaders`
            // 遍历的就是它，所以这张表里的内容直接回答「原生会给哪些精灵换 phantom 材质」。
            // 这一项与下面按控制器链表读的节段不重复：控制器链表是 Ammoconda 专用，这张表是通用的。
            int bodies = 0;
            HealthHaver haver = null;
            try { haver = actor.healthHaver; } catch (Exception) { haver = null; }
            if (haver != null && haver.bodySprites != null)
                for (int i = 0; i < haver.bodySprites.Count && i < 16; i++)
                {
                    tk2dBaseSprite body = haver.bodySprites[i];
                    if (body == null) continue;
                    string bodyName = body.gameObject != null ? body.gameObject.name : "-";
                    line.Append(" body").Append(i).Append('=')
                        .Append(EnemyRosterPartShader(body)).Append('@').Append(bodyName);
                    bodies++;
                }
            line.Append(" bodies=").Append(bodies);
            // 主机：`AIActor.UpdateBlackPhantomShaders` 还有一条**不在 `bodySprites` 里**的换色路径——
            // `aiShooter.CurrentGun.GetSprite()`（`decompiled/AIActor.cs:1343-1372`，`_ApplyFade=0.3`），
            // 并且 `BecomeBlackPhantom` 会重置 `m_cachedBodySpriteCount`（`:1910`）让它真的执行。
            // 不读这一项，「子部件谓词是否漏了枪」就只能靠推理。这里如实记本端有没有这把枪、它是什么 shader。
            Gun shooterGun = null;
            try { shooterGun = actor.aiShooter != null ? actor.aiShooter.CurrentGun : null; }
            catch (Exception) { shooterGun = null; }
            tk2dBaseSprite gunSprite = null;
            try { gunSprite = shooterGun != null ? shooterGun.GetSprite() : null; }
            catch (Exception) { gunSprite = null; }
            line.Append(" shooterGun=").Append(shooterGun != null ? 1 : 0)
                .Append(" gunSprite=").Append(gunSprite != null
                    ? EnemyRosterPartShader(gunSprite) + '@' + (gunSprite.gameObject != null ? gunSprite.gameObject.name : "-")
                    : "-");
            // 主机：原生节段链表（`Body` 的第一项是头部自身，跳过它——头部由根精灵那条读数负责）。
            BashelliskHeadController head = null;
            try { head = actor.GetComponent<BashelliskHeadController>(); } catch (Exception) { head = null; }
            if (head != null && head.Body != null)
                foreach (BashelliskSegment segment in head.Body)
                {
                    if (segment == null || ReferenceEquals(segment, head) || segment.sprite == null) continue;
                    if (count >= 16) break;
                    line.Append(" part").Append(count).Append('=')
                        .Append(EnemyRosterPartShader(segment.sprite));
                    count++;
                }
        }
        else
        {
            // 客机：产品建的节段视图。它们是**根**对象（`CreateRocketSprite` 里 `new GameObject(name)`，
            // 不设父节点，位置由 `ApplyReplicaBodyPose` 直接写世界坐标），所以 `GetComponentsInChildren`
            // 一个都找不到 —— 必须全场扫。名字 `EtgmBossPart_<wireId>_<i>` 带本具的连线 id，
            // 按它过滤才不会抓到同一场景里别的 Boss 的节段。
            string prefix = "EtgmBossPart_" + wireId + "_";
            UnityEngine.Object[] found = null;
            try { found = UnityEngine.Object.FindObjectsOfType(typeof(tk2dBaseSprite)); }
            catch (Exception) { found = null; }
            if (found != null)
                for (int i = 0; i < found.Length; i++)
                {
                    tk2dBaseSprite sprite = found[i] as tk2dBaseSprite;
                    if (sprite == null || sprite.gameObject == null) continue;
                    if (!sprite.gameObject.name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    if (count >= 16) break;
                    line.Append(" part").Append(count).Append('=').Append(EnemyRosterPartShader(sprite));
                    count++;
                }
        }
        line.Append(" parts=").Append(count);
        // 第一次读到「本端有节段」时存一张图。票面的判据是「客机侧真实呈现（不是占位、不是静默不画）」，
        // 而那三个读数（IsBlackPhantom / shader 名 / renderer.enabled）都是元数据 —— 它们能说明
        // 材质换对了、renderer 开着，但说明不了画面里真的有这具 Boss。只有截图是像素证据。
        // 只在**已经读到节段**的那一次拍，一拍即止（不刷盘）。
        if (count > 0 && !partShot)
        {
            partShot = true;
            long shotTc = EnemyRosterClock();
            CaptureProbeScreenshot(Path.Combine(Path.Combine(output, "roster-parts"),
                guid + "-" + who + "-parts-tc" + shotTc + ".png"));
            Log("ROSTER-PART-SHOT role=" + who + " guid=" + guid + " parts=" + count + " tc=" + shotTc);
        }
        string text = line.ToString();
        string key = who + "/" + guid;
        string previous;
        if (enemyRosterPartLogged.TryGetValue(key, out previous) && previous == text) return;
        if (enemyRosterPartLogged.Count > 256) return;
        enemyRosterPartLogged[key] = text;
        Log("ROSTER-PART-SHADER role=" + who + " guid=" + guid
            + " inst=" + actor.gameObject.GetInstanceID()
            + " tc=" + EnemyRosterClock() + " " + text);
    }

    private static string EnemyRosterPartShader(tk2dBaseSprite sprite)
    {
        if (sprite == null || sprite.renderer == null) return "-";
        Material shared = sprite.renderer.sharedMaterial;
        int drawn = sprite.renderer.enabled && sprite.gameObject.activeInHierarchy ? 1 : 0;
        string name = shared == null || shared.shader == null ? "-" : shared.shader.name;
        return drawn + ":" + name;
    }

    // #202/#371：钥匙/Chance 子弹（KeybulletFleeBehavior）的**只读可视读证**，默认关闭。
    //   * 只有 `ETGM_PROBE_KEYBULLET_VISUAL_TRACE=1`、名单里同时出现下面两个 GUID、且名单开了 `form`
    //     才落地；开关是名单开始时定的一次性静态 bool，`EnemyRosterKeybulletVisualOn()` 在旧去重之前
    //     返回，未请求时每帧只多一次静态 bool 读，不写日志、不碰对象，旧输出一个字节不变。
    //   * 它不是像素判据、也不自产 PASS：每行只写这一具当帧的只读读数。renderer 与 metadata（原生控制器
    //     state、产品 `keybulletFades`）都是**元数据**，不能替代客机实际画出来的东西。
    //   * 只用 `sharedMaterial`（`.material` 会实例化材质＝改产品），不调用任何产品方法、不写产品字段。
    //   * 每实例至多 1200 行、至多 16 具；到顶必须写 `KEYBULLET-VIS-CAP`，不允许静默失证。
    private const int EnemyRosterKeybulletVisualLineMax = 1200;
    private const int EnemyRosterKeybulletVisualInstanceMax = 16;
    private const string EnemyRosterKeybulletGuidA = "a446c626b56d4166915a4e29869737fd";
    private const string EnemyRosterKeybulletGuidB = "699cd24270af4cd183d671090d8323a1";
    private static bool EnemyRosterKeybulletVisual;
    private static readonly HashSet<int> EnemyRosterKeybulletVisualLost = new HashSet<int>();

    private sealed class EnemyRosterKeybulletVisualSlot
    {
        public AIActor actor;
        public int instance;
        public string guid;
        public int lines;
        public long dropped;
        public float lastCapLog = -1f;
    }

    private readonly List<EnemyRosterKeybulletVisualSlot> enemyRosterKeybulletVisuals =
        new List<EnemyRosterKeybulletVisualSlot>();

    private static bool EnemyRosterKeybulletVisualOn() { return EnemyRosterKeybulletVisual; }

    // 名单开始时定一次。`env` 未设置时完全不打印、不改变旧运行输出；设了但条件不满足就明说 OFF 的理由，
    // 免得「没有 KEYBULLET-VIS 行」被误读成「没有缺陷」。
    private void EnemyRosterKeybulletVisualArm(List<string> guids, List<string> options)
    {
        EnemyRosterKeybulletVisual = false;
        EnemyRosterKeybulletVisualLost.Clear();
        enemyRosterKeybulletVisuals.Clear();
        string env = Environment.GetEnvironmentVariable("ETGM_PROBE_KEYBULLET_VISUAL_TRACE");
        if (env == null) return;
        bool first = false, second = false, form = false;
        for (int i = 0; i < guids.Count; i++)
        {
            if (string.Equals(guids[i], EnemyRosterKeybulletGuidA, StringComparison.OrdinalIgnoreCase)) first = true;
            if (string.Equals(guids[i], EnemyRosterKeybulletGuidB, StringComparison.OrdinalIgnoreCase)) second = true;
            if (i < options.Count && EnemyRosterOptionFlag(options[i], "form")) form = true;
        }
        EnemyRosterKeybulletVisual = env == "1" && first && second && form;
        Log("KEYBULLET-VIS-ARM role=" + role + " env=" + EnemyRosterKeybulletText(env, 16)
            + " guidA=" + (first ? 1 : 0) + " guidB=" + (second ? 1 : 0) + " form=" + (form ? 1 : 0)
            + " on=" + (EnemyRosterKeybulletVisual ? 1 : 0) + " tc=" + EnemyRosterClock());
    }

    // 一具一行。只有两个目标 GUID 才落地：其它 GUID 即使开了 trace 也不写，绝不给别的怪伪造通路。
    private void EnemyRosterKeybulletVisualSample(AIActor actor, string guid)
    {
        if (!EnemyRosterKeybulletVisual || actor == null || actor.gameObject == null) return;
        bool target = string.Equals(guid, EnemyRosterKeybulletGuidA, StringComparison.OrdinalIgnoreCase)
            || string.Equals(guid, EnemyRosterKeybulletGuidB, StringComparison.OrdinalIgnoreCase);
        if (!target) return;
        int instance;
        try { instance = actor.GetInstanceID(); } catch (Exception) { return; }
        EnemyRosterKeybulletVisualSlot slot = null;
        for (int i = 0; i < enemyRosterKeybulletVisuals.Count; i++)
        {
            EnemyRosterKeybulletVisualSlot candidate = enemyRosterKeybulletVisuals[i];
            if (candidate.instance == instance && ReferenceEquals(candidate.actor, actor)) { slot = candidate; break; }
        }
        if (slot == null)
        {
            if (enemyRosterKeybulletVisuals.Count >= EnemyRosterKeybulletVisualInstanceMax)
            {
                // 每一具被上限挤掉的实例各记一条，不能只记第一次：否则「后来那几具」是静默失证。
                if (EnemyRosterKeybulletVisualLost.Add(instance))
                {
                    Log("KEYBULLET-VIS-CAP role=" + role + " guid=" + guid + " inst=" + instance
                        + " reason=instances max=" + EnemyRosterKeybulletVisualInstanceMax
                        + " registered=" + enemyRosterKeybulletVisuals.Count + " tc=" + EnemyRosterClock());
                }
                return;
            }
            slot = new EnemyRosterKeybulletVisualSlot();
            slot.actor = actor;
            slot.instance = instance;
            slot.guid = guid;
            enemyRosterKeybulletVisuals.Add(slot);
        }
        if (slot.lines >= EnemyRosterKeybulletVisualLineMax)
        {
            slot.dropped++;
            if (Time.realtimeSinceStartup - slot.lastCapLog >= 1f)
            {
                slot.lastCapLog = Time.realtimeSinceStartup;
                Log("KEYBULLET-VIS-CAP role=" + role + " guid=" + guid + " inst=" + instance
                    + " reason=rows max=" + EnemyRosterKeybulletVisualLineMax + " lines=" + slot.lines
                    + " dropped=" + slot.dropped + " tc=" + EnemyRosterClock());
            }
            return;
        }
        uint sampleTc = EnemyRosterClock();
        int frameCount = Time.frameCount;
        string error = null;
        int wire = -1;   // -1 = 产品表里没有这一具；wire 0 是合法值，不拿它当「未知」。
        try { wire = EnemyRosterKeybulletWireId(actor); }
        catch (Exception error1) { error = enemyRosterKeybulletError(error, error1); }
        string bodyShader = "-", bodyAlpha = "-", height = "-", overrideMaterial = "-";
        string bodyEnabled = "-", bodyActive = "-";
        tk2dBaseSprite sprite = null;
        try { sprite = actor.sprite; } catch (Exception error1) { error = enemyRosterKeybulletError(error, error1); }
        if (sprite != null)
        {
            try
            {
                Renderer renderer = sprite.renderer;
                if (renderer != null)
                {
                    bodyEnabled = renderer.enabled ? "1" : "0";
                    bodyActive = renderer.gameObject != null && renderer.gameObject.activeInHierarchy ? "1" : "0";
                    Material shared = renderer.sharedMaterial;   // 只用 sharedMaterial：`.material` 会实例化材质
                    bodyShader = shared != null && shared.shader != null
                        ? EnemyRosterKeybulletText(shared.shader.name, 48) : "-";
                }
                Color body = sprite.color;
                bodyAlpha = EnemyRosterQuantize(body.a);
                height = sprite.HeightOffGround.ToString("0.00", CultureInfo.InvariantCulture);
                overrideMaterial = sprite.usesOverrideMaterial ? "1" : "0";
            }
            catch (Exception error1) { error = enemyRosterKeybulletError(error, error1); }
        }
        string shadowAlpha = "-", shadowEnabled = "-", shadowActive = "-", shadowSprite = "-";
        try
        {
            GameObject shadow = actor.ShadowObject;
            if (shadow != null)
            {
                shadowActive = shadow.activeInHierarchy ? "1" : "0";
                tk2dSprite actual = shadow.GetComponent<tk2dSprite>();
                if (actual != null)
                {
                    Color tint = actual.color;
                    shadowAlpha = EnemyRosterQuantize(tint.a);
                    shadowSprite = actual.spriteId.ToString(CultureInfo.InvariantCulture);
                    Renderer shadowRenderer = actual.renderer;
                    shadowEnabled = shadowRenderer != null ? (shadowRenderer.enabled ? "1" : "0") : "-";
                }
            }
        }
        catch (Exception error1) { error = enemyRosterKeybulletError(error, error1); }
        string phantom = "-", force = "-", prevent = "-";
        try
        {
            phantom = actor.IsBlackPhantom ? "1" : "0";
            force = actor.ForceBlackPhantom ? "1" : "0";
            prevent = actor.PreventBlackPhantom ? "1" : "0";
        }
        catch (Exception error1) { error = enemyRosterKeybulletError(error, error1); }
        string clip = "-", clipFrame = "-", playing = "-";
        try
        {
            tk2dSpriteAnimator animator = actor.spriteAnimator;
            if (animator != null)
            {
                tk2dSpriteAnimationClip current = animator.CurrentClip;
                if (current != null)
                {
                    clip = EnemyRosterKeybulletText(current.name, 48);
                    clipFrame = animator.CurrentFrame.ToString(CultureInfo.InvariantCulture);
                    playing = animator.Playing ? "1" : "0";
                }
            }
        }
        catch (Exception error1) { error = enemyRosterKeybulletError(error, error1); }
        // 产品自己的 `keybulletFades` 记录（applied/elapsed/misses）是元数据，按 instance + 引用配对；
        // 读不到就是 `-`，不补零。
        string fadeApplied = "-", fadeElapsed = "-", fadeMisses = "-";
        try
        {
            IDictionary fades = Field<IDictionary>("keybulletFades");
            if (fades != null)
            {
                foreach (DictionaryEntry entry in fades)
                {
                    if (!(entry.Key is int) || (int)entry.Key != slot.instance) continue;
                    object fade = entry.Value;
                    if (fade == null) continue;
                    AIActor owner = null;
                    try { owner = Member<AIActor>(fade, "actor"); } catch (Exception) { owner = null; }
                    if (owner == null || !ReferenceEquals(owner, actor)) continue;
                    fadeApplied = Member<bool>(fade, "applied") ? "1" : "0";
                    fadeElapsed = Member<float>(fade, "elapsed").ToString("0.000", CultureInfo.InvariantCulture);
                    fadeMisses = Member<int>(fade, "misses").ToString(CultureInfo.InvariantCulture);
                    break;
                }
            }
        }
        catch (Exception error1) { error = enemyRosterKeybulletError(error, error1); }
        // 原生控制器的 state 只是 metadata：它不能替客机回答「画出来了没有」，行里也只当注释读。
        string formAdapter = "-", formState = "-";
        try
        {
            KeybulletFleeBehavior flee = EnemyRosterFindBehavior<KeybulletFleeBehavior>(actor.behaviorSpeculator);
            if (flee != null)
            {
                formAdapter = "keybullet";
                formState = EnemyRosterInt(EnemyRosterKeybulletState, flee).ToString(CultureInfo.InvariantCulture);
            }
        }
        catch (Exception error1) { error = enemyRosterKeybulletError(error, error1); }
        slot.lines++;
        Log("KEYBULLET-VIS role=" + role + " guid=" + guid + " inst=" + slot.instance + " wire=" + wire
            + " tc=" + sampleTc + " frameCount=" + frameCount
            + " bodyShader=" + bodyShader + " bodyAlpha=" + bodyAlpha + " height=" + height
            + " overrideMaterial=" + overrideMaterial + " bodyEnabled=" + bodyEnabled
            + " bodyActive=" + bodyActive
            + " shadowAlpha=" + shadowAlpha + " shadowEnabled=" + shadowEnabled
            + " shadowActive=" + shadowActive + " shadowSprite=" + shadowSprite
            + " phantom=" + phantom + " force=" + force + " prevent=" + prevent
            + " clip=" + clip + " clipFrame=" + clipFrame + " playing=" + playing
            + " fadeApplied=" + fadeApplied + " fadeElapsed=" + fadeElapsed + " fadeMisses=" + fadeMisses
            + " formAdapter=" + formAdapter + " formState=" + formState
            + (error != null ? " read-error=" + error : ""));
    }

    private int EnemyRosterKeybulletWireId(AIActor actor)
    {
        IDictionary states = Field<IDictionary>("enemyStates");
        if (states == null) return -1;
        foreach (DictionaryEntry entry in states)
        {
            if (entry.Value == null) continue;
            AIActor candidate = Member<AIActor>(entry.Value, "actor");
            if (candidate == null || !ReferenceEquals(candidate, actor)) continue;
            object key = entry.Key;
            if (key is int) return unchecked((ushort)(int)key);
            if (key is ushort) return (ushort)key;
            if (key is uint) return unchecked((ushort)(uint)key);
            if (key is byte) return (byte)key;
            return -1;
        }
        return -1;
    }

    private static string enemyRosterKeybulletError(string prior, Exception error)
    {
        return prior != null ? prior : error.GetType().Name;
    }

    // 值里不能出现空格或 '='，否则「固定字段名」的 reader 会被名称里的空格拆错列。
    private static string EnemyRosterKeybulletText(string value, int max)
    {
        if (string.IsNullOrEmpty(value)) return "-";
        string text = value.Replace(' ', '_').Replace('=', '_').Replace(';', '_');
        if (text.Length > max) text = text.Substring(0, max);
        return text.Length == 0 ? "-" : text;
    }

    // #371：形态可观测面（只读）。adapter/state/flags 逐字照抄产品自己的适配器含义
    // （`src/EtgMultiplayerEnemyForm.cs` 的 `ReadEnemyForm`），再补上肉眼可见、状态值读不出来的那些位：
    //   * adapter/state/flags —— 这一具在哪个形态；
    //   * vis      —— 身体 renderer 真画在屏幕上没有（`activeInHierarchy && enabled`）；
    //   * tint     —— 身体材质的覆盖色（`_OverrideColor`）四通道量化，CoalGuy 的火 / 受击染色走这条；
    //   * shader   —— 身体材质 shader 名（`TransformBehavior` / Keybullet 消失时换的就是它）；
    //   * parts    —— 逐 `BodyPartController` 的「启用/激活」两位（Shelleton 头部脱落走这条）；
    //   * shadow   —— 影子对象在不在、sid；
    //   * goop     —— `GoopDoer.enabled` 与 `defaultGoopRadius`（T-Bulon 变身后按剪辑进度收半径）；
    //   * gone/collides —— 产品 0xD4 真正贴给客机的那两个结果位；
    //   * hp       —— 当前/最大血量（T-Bulon 变身 `SetHealthMaximum(50)`、GripMaster 的 End 都是血量事实）。
    // 一次只读；值串没变就不写行（与 `ROSTER-ATTACH` 同一去重口径）。不调用任何产品方法。
    private void EnemyRosterFormSample(AIActor actor, string guid, string who, string key)
    {
        if (actor == null || actor.gameObject == null) return;
        // #202/#371：默认关闭的钥匙/Chance 子弹可视读证，必须在旧去重之前逐帧采（去重会把没变的帧吞掉）。
        if (EnemyRosterKeybulletVisualOn()) EnemyRosterKeybulletVisualSample(actor, guid);
        long stamp = ((long)actor.gameObject.GetInstanceID() << 8) ^ (uint)key.GetHashCode();
        System.Text.StringBuilder line = new System.Text.StringBuilder();
        try
        {
            GameObject go = actor.gameObject;
            string adapter = "none";
            int state = -1, flags = 0;
            BloodbulonController blood = go.GetComponent<BloodbulonController>();
            TBulonController tbulon = go.GetComponent<TBulonController>();
            ShelletonRespawnController shelleton = go.GetComponent<ShelletonRespawnController>();
            GripMasterController grip = go.GetComponent<GripMasterController>();
            BehaviorSpeculator speculator = null;
            try { speculator = actor.behaviorSpeculator; } catch (Exception) { speculator = null; }
            TransformBehavior transform = EnemyRosterFindBehavior<TransformBehavior>(speculator);
            KeybulletFleeBehavior flee = EnemyRosterFindBehavior<KeybulletFleeBehavior>(speculator);
            if (blood != null) { adapter = "bloodbulon"; state = EnemyRosterInt(EnemyRosterBloodbulonState, blood); }
            else if (tbulon != null) { adapter = "tbulon"; state = EnemyRosterInt(EnemyRosterTBulonState, tbulon); }
            else if (shelleton != null) { adapter = "shelleton"; state = EnemyRosterInt(EnemyRosterShelletonState, shelleton); }
            else if (grip != null) { adapter = "gripmaster"; state = EnemyRosterInt(EnemyRosterGripMasterEnemy, grip); }
            else if (transform != null) { adapter = "transform"; state = EnemyRosterInt(EnemyRosterTransformState, transform); }
            else if (flee != null) { adapter = "keybullet"; state = EnemyRosterInt(EnemyRosterKeybulletState, flee); }
            if (blood != null && EnemyRosterBool(EnemyRosterBloodbulonTransitioning, blood)) flags |= 1;
            // #166：`GripMasterBehavior` 那一声 `Play_ENM_Grip_Master_Lockon_01` 只在
            // `Update()` 的两道门都过之后才发（`GripMasterBehavior.cs:69-83`）：
            // ① `IsReady()`（`BasicAttackBehavior.cs:225`，含血量/距离/冷却/墙角闸）
            // ② `m_behaviorSpeculator.TargetRigidbody != null`。
            // 不把这两项读出来，「为什么没发那一声」就只能靠猜闸门。
            // 只读属性/字段，不调用任何会改变状态的方法。
            if (grip != null)
            {
                GripMasterBehavior gripBehavior = EnemyRosterFindBehavior<GripMasterBehavior>(speculator);
                line.Append(" gripReady=").Append(gripBehavior != null && gripBehavior.IsReady() ? 1 : 0);
                line.Append(" gripHasBehavior=").Append(gripBehavior != null ? 1 : 0);
                bool hasTarget = false;
                try { hasTarget = actor.TargetRigidbody != null; } catch (Exception) { hasTarget = false; }
                line.Append(" gripTarget=").Append(hasTarget ? 1 : 0);
                // `End()` 会把 `AttackBehaviors[0].Probability=0`、`[1]=1`（`GripMasterController.cs:184-185`），
                // 也就是**按索引**切换哪一个攻击在跑。若 `GripMasterBehavior` 恰好在索引 0，
                // 变身之后它就永远不会再 Update，那一声 Lockon 也就永远不发。
                // 这里把每个条目的类型名与概率读出来，直接回答「变身后跑的是哪一个」。
                try
                {
                    AttackBehaviorGroup group = speculator != null ? speculator.AttackBehaviorGroup : null;
                    if (group != null && group.AttackBehaviors != null)
                        for (int g = 0; g < group.AttackBehaviors.Count && g < 4; g++)
                        {
                            AttackBehaviorGroup.AttackGroupItem item = group.AttackBehaviors[g];
                            if (item == null) continue;
                            line.Append(" ab").Append(g).Append('=')
                                .Append(item.Behavior != null ? item.Behavior.GetType().Name : "-")
                                .Append(':').Append(item.Probability.ToString("0.0", CultureInfo.InvariantCulture));
                        }
                }
                catch (Exception) { }
            }
            if (tbulon != null && (state == 1 || state == 2)) flags |= 1;
            if (transform != null && (state == 1 || state == 3)) flags |= 1;
            if (flee != null && state == 3) flags |= 1;
            bool gone = false, collides = false;
            try { gone = actor.IsGone; } catch (Exception) { gone = false; }
            try { collides = actor.specRigidbody != null && actor.specRigidbody.CollideWithOthers; }
            catch (Exception) { collides = false; }
            if (gone) flags |= 2;
            if (!collides) flags |= 4;
            line.Append("adapter=").Append(adapter).Append(" state=").Append(state).Append(" flags=").Append(flags)
                .Append(" gone=").Append(gone ? 1 : 0).Append(" collides=").Append(collides ? 1 : 0);
            // 血量：`HealthHaver` 是原生账，只读。
            HealthHaver health = actor.healthHaver;
            if (health != null)
            {
                line.Append(" hp=").Append(health.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture))
                    .Append("/").Append(health.GetMaxHealth().ToString("0.0", CultureInfo.InvariantCulture));
            }
            // 身体渲染：画没画、什么颜色、哪个 shader。
            tk2dBaseSprite sprite = actor.sprite;
            bool vis = sprite != null && sprite.renderer != null && sprite.renderer.enabled
                && sprite.renderer.gameObject.activeInHierarchy;
            line.Append(" vis=").Append(vis ? 1 : 0);
            if (sprite != null && sprite.renderer != null && sprite.renderer.material != null)
            {
                Material material = sprite.renderer.material;
                Color tint = material.GetColor("_OverrideColor");
                line.Append(" tint=").Append(EnemyRosterQuantize(tint.r)).Append(',')
                    .Append(EnemyRosterQuantize(tint.g)).Append(',')
                    .Append(EnemyRosterQuantize(tint.b)).Append(',')
                    .Append(EnemyRosterQuantize(tint.a));
                line.Append(" shader=").Append(material.shader != null ? material.shader.name : "-");
            }
            // `sprite.color` 是顶点色（原生 `KeybulletFleeBehavior` 的淡出写的就是它，受击闪光写的是
            // 材质的 `_OverrideColor`，两者不是一回事）。不采这一项，「客机有没有真的淡出」就没有读数。
            if (sprite != null)
            {
                Color body = sprite.color;
                line.Append(" salpha=").Append(EnemyRosterQuantize(body.a));
            }
            // 逐身体部位：Shelleton 的脱落/再生就在这几个位上。
            BodyPartController[] parts = null;
            try { parts = actor.GetComponentsInChildren<BodyPartController>(true); }
            catch (Exception) { parts = null; }
            if (parts != null && parts.Length > 0)
            {
                line.Append(" parts=");
                for (int i = 0; i < parts.Length && i < 8; i++)
                {
                    BodyPartController part = parts[i];
                    if (part == null) { line.Append(i == 0 ? "" : ",").Append('-'); continue; }
                    line.Append(i == 0 ? "" : ",")
                        .Append(part.enabled ? 1 : 0).Append(part.gameObject.activeInHierarchy ? 1 : 0);
                }
            }
            GameObject shadow = actor.ShadowObject;
            if (shadow != null)
            {
                tk2dSprite shadowSprite = shadow.GetComponent<tk2dSprite>();
                line.Append(" shadow=").Append(shadow.activeInHierarchy ? 1 : 0).Append(':')
                    .Append(shadowSprite != null ? shadowSprite.spriteId : -1);
            }
            GoopDoer goop = null;
            try { goop = go.GetComponent<GoopDoer>(); } catch (Exception) { goop = null; }
            if (goop != null)
            {
                line.Append(" goop=").Append(goop.enabled ? 1 : 0)
                    .Append(" goopR=").Append(goop.defaultGoopRadius.ToString("0.00", CultureInfo.InvariantCulture));
            }
        }
        catch (Exception error)
        {
            line.Append("error=").Append(error.GetType().Name);
        }
        string text = line.ToString();
        string previous;
        if (enemyRosterFormLogged.TryGetValue(stamp, out previous) && previous == text) return;
        if (enemyRosterFormLogged.Count > 512) return;
        enemyRosterFormLogged[stamp] = text;
        // `inst` 是这一具的 Unity 实例 id：客机副本从产品表里退休（`id=`）之后仍会被以 `obj=` 采到，
        // 只有它对得上「还是同一具」。分析器按 inst 归并实例，不按 key。
        Log("ROSTER-FORM-US role=" + who + " guid=" + guid + " key=" + key
            + " inst=" + actor.gameObject.GetInstanceID()
            + " tc=" + EnemyRosterClock() + " form=" + text);
    }

    private static int EnemyRosterInt(FieldInfo field, object owner)
    {
        if (field == null || owner == null) return -1;
        try
        {
            object raw = field.GetValue(owner);
            if (raw is Enum) return Convert.ToInt32(raw);
            if (raw is int) return (int)raw;
            return raw is bool && (bool)raw ? 1 : 0;
        }
        catch (Exception) { return -1; }
    }

    private static bool EnemyRosterBool(FieldInfo field, object owner)
    {
        if (field == null || owner == null) return false;
        try { object raw = field.GetValue(owner); return raw is bool && (bool)raw; }
        catch (Exception) { return false; }
    }

    private static string EnemyRosterQuantize(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return "-";
        return ((int)Math.Round(Mathf.Clamp01(value) * 100f)).ToString(CultureInfo.InvariantCulture);
    }

    // 与产品 `FindBehavior` 同一套扫描（含 `AttackBehaviorGroup` 下钻）：形态行为不挂在 GameObject 上，
    // 只在 speculator 的列表里。这里只是照抄一份只读的，用来读同一批字段。
    private static T EnemyRosterFindBehavior<T>(BehaviorSpeculator speculator) where T : class
    {
        if (speculator == null) return null;
        System.Collections.IList[] lists;
        try
        {
            lists = new System.Collections.IList[]
            {
                speculator.OverrideBehaviors, speculator.TargetBehaviors, speculator.MovementBehaviors,
                speculator.AttackBehaviors, speculator.OtherBehaviors
            };
        }
        catch (Exception) { return null; }
        for (int l = 0; l < lists.Length; l++)
        {
            System.Collections.IList list = lists[l];
            if (list == null) continue;
            for (int i = 0; i < list.Count; i++)
            {
                T direct = list[i] as T;
                if (direct != null) return direct;
                AttackBehaviorGroup group = list[i] as AttackBehaviorGroup;
                if (group == null) continue;
                T nested = EnemyRosterScanGroup<T>(group, 0);
                if (nested != null) return nested;
            }
        }
        return null;
    }

    private static T EnemyRosterScanGroup<T>(AttackBehaviorGroup group, int depth) where T : class
    {
        if (group == null || depth > 4) return null;
        System.Collections.IList items = null;
        try { items = group.AttackBehaviors; }
        catch (Exception) { items = null; }
        if (items == null) return null;
        for (int i = 0; i < items.Count; i++)
        {
            AttackBehaviorGroup.AttackGroupItem item = items[i] as AttackBehaviorGroup.AttackGroupItem;
            if (item == null) continue;
            T candidate = item.Behavior as T;
            if (candidate != null) return candidate;
            AttackBehaviorGroup inner = item.Behavior as AttackBehaviorGroup;
            if (inner != null)
            {
                T nested = EnemyRosterScanGroup<T>(inner, depth + 1);
                if (nested != null) return nested;
            }
        }
        return null;
    }

    // 变形/重生之后，房间里那一具已经是**新**的 `AIActor`。按 guid 取离原位最近的那一具；取不到
    // 就保留旧引用（旧的那具会被原生 `EraseFromExistence` 销毁，采样自然停下来）。
    private static AIActor EnemyRosterFindLive(RoomHandler room, string guid, AIActor previous)
    {
        if (room == null) return previous;
        AIActor best = null;
        float bestDistance = float.MaxValue;
        Vector2 origin = previous != null ? previous.CenterPosition : Vector2.zero;
        try
        {
            foreach (AIActor candidate in StaticReferenceManager.AllEnemies)
            {
                if (candidate == null || candidate.healthHaver == null || candidate.healthHaver.IsDead) continue;
                string candidateGuid = null;
                try { candidateGuid = candidate.EnemyGuid; }
                catch (Exception) { candidateGuid = null; }
                if (candidateGuid != guid) continue;
                float distance = (candidate.CenterPosition - origin).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = candidate;
            }
        }
        catch (Exception) { return previous; }
        return best != null ? best : previous;
    }

    private static string EnemyRosterActorGuid(AIActor actor, string fallback)
    {
        try
        {
            string guid = actor != null ? actor.EnemyGuid : null;
            return string.IsNullOrEmpty(guid) ? fallback : guid;
        }
        catch (Exception) { return fallback; }
    }

    private static string EnemyRosterNodePath(AIActor actor, Transform node)
    {
        if (node == null) return "?";
        Transform root = actor != null ? actor.transform : null;
        if (root == null || node == root) return "/";
        System.Text.StringBuilder path = new System.Text.StringBuilder();
        Transform walk = node;
        int guard = 32;
        while (walk != null && walk != root && guard-- > 0)
        {
            path.Insert(0, "/" + walk.name);
            walk = walk.parent;
        }
        return path.Length == 0 ? "/" : path.ToString();
    }

    private void EnemyRosterRootEnd(Dictionary<string, EnemyRosterRoot> roots)
    {
        if (roots == null) return;
        foreach (KeyValuePair<string, EnemyRosterRoot> pair in roots)
        {
            EnemyRosterRoot root = pair.Value;
            string slots = "";
            foreach (KeyValuePair<string, EnemyRosterRootSlot> slot in root.slots)
                slots += (slots.Length == 0 ? "" : ",") + slot.Key + "/" + slot.Value.tag + ":" + slot.Value.lines;
            Log("ROSTER-ROOT-END role=" + role + " guid=" + root.guid + " label=" + root.label
                + " spawns=" + root.spawns + " slots=" + (slots.Length == 0 ? "-" : slots)
                + " tc=" + EnemyRosterClock());
        }
        // 窗口到期：把仍在 watch 里的每一具按**未观测到销毁**收尾。有这一行，分析器才有合法依据把
        // 「没有 GONE」判成 unverifiable（观测窗口提前结束），而不是拿最后一行 STATE 顶替。
        foreach (KeyValuePair<int, EnemyRosterRootLife> pair in enemyRosterRootLives)
        {
            EnemyRosterRootLife life = pair.Value;
            Log("ROSTER-ROOT-LIFE-END role=" + role + " guid=" + life.guid + " label=" + life.label
                + " key=" + life.key + " wireId=" + life.wireId + " instance=" + life.instance
                + " gone=" + (life.gone ? 1 : 0) + " polls=" + life.polls
                + " lastAliveTc=" + life.lastAliveTc + " lastDrawnTc=" + life.lastDrawnTc
                + " tc=" + EnemyRosterClock());
        }
        Log("ROSTER-ROOT-END role=" + role + " entries=" + roots.Count + " tc=" + EnemyRosterClock());
    }

    private void EnemyRosterDeathLine(EnemyRosterDeathDeath watch, string tag, string extra)
    {
        if (watch == null) return;
        if (watch.lines >= EnemyRosterDeathRingMax) { watch.drops++; return; }
        watch.lines++;
        Log(tag + " idx=" + watch.index + " frame=" + Time.frameCount
            + " dt=" + (Time.realtimeSinceStartup - watch.started).ToString("0.000", CultureInfo.InvariantCulture)
            + " tc=" + EnemyRosterClock() + " " + extra);
    }

    private void EnemyRosterDeathSample(EnemyRosterDeathDeath watch)
    {
        if (watch == null || watch.retired) return;
        HealthHaver health = watch.health;
        tk2dSpriteAnimator animator = watch.animator;
        bool dead = health != null && health.IsDead;
        bool alive = health != null && health.GetCurrentHealth() > 0f;
        // `CurrentFrame` 走的是 `currentClip.wrapMode`，剪辑为空时原生实现自己会抛 NRE
        //（native-370g 实测：刚生成、还没播过任何剪辑的那几帧）。所以先判剪辑，再读帧号。
        tk2dSpriteAnimationClip current = animator != null ? animator.CurrentClip : null;
        string clip = current != null ? current.name : "-";
        int frame = current != null ? animator.CurrentFrame : -1;
        bool playing = current != null && animator.Playing;
        bool animatorOn = animator != null && animator.enabled;
        string state = (dead ? 1 : 0) + "/" + (alive ? 1 : 0) + "/" + clip + "/" + frame + "/"
            + (playing ? 1 : 0) + "/" + (animatorOn ? 1 : 0);
        if (state == watch.lastState) return;
        watch.lastState = state;
        if (dead && watch.deadFrame < 0) watch.deadFrame = Time.frameCount;
        if (dead && watch.deadAt < 0f) watch.deadAt = Time.realtimeSinceStartup;
        if (frame > watch.maxFrame) watch.maxFrame = frame;
        if (!string.IsNullOrEmpty(clip) && clip != "-") watch.deathClip = clip;
        EnemyRosterDeathLine(watch, "ROSTER-DEATH-STATE",
            "dead=" + (dead ? 1 : 0) + " hp=" + (health != null
                ? health.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture) : "-")
            + " clip=" + clip + " frame=" + frame + " playing=" + (playing ? 1 : 0)
            + " animEnabled=" + (animatorOn ? 1 : 0));
    }

    private void EnemyRosterDeathEnd(EnemyRosterDeathDeath watch)
    {
        if (watch == null) return;
        EnemyRosterDeathLine(watch, "ROSTER-DEATH-KILL", "dead=" + (watch.health != null && watch.health.IsDead ? 1 : 0)
            + " preDeath=" + (watch.preDeath ? 1 : 0)
            + " preDeathFrame=" + watch.preDeathFrame
            + " preDeathDt=" + (watch.preDeath
                ? (watch.preDeathAt - watch.started).ToString("0.000", CultureInfo.InvariantCulture) : "-")
            + " deadFrame=" + watch.deadFrame + " clip=" + watch.deathClip + " maxFrame=" + watch.maxFrame);
    }

    private void EnemyRosterDeathRetire(EnemyRosterDeathDeath watch)
    {
        if (watch == null || watch.retired) return;
        watch.retired = true;
        if (watch.preDeathHook != null && watch.health != null)
        {
            try { watch.health.OnPreDeath -= watch.preDeathHook; }
            catch (Exception) { }
        }
        Log("ROSTER-DEATH-END idx=" + watch.index
            + " preDeath=" + (watch.preDeath ? 1 : 0)
            + " preDeathFrame=" + watch.preDeathFrame
            + " preDeathClock=" + watch.preDeathClock
            + " deadFrame=" + watch.deadFrame
            + " clip=" + watch.deathClip + " maxFrame=" + watch.maxFrame
            + " lines=" + watch.lines + " drops=" + watch.drops
            + " tc=" + EnemyRosterClock());
    }

    private static bool EnemyRosterOptionFlag(string options, string name)
    {
        foreach (string option in options.Split(';'))
            if (option.Trim() == name) return true;
        return false;
    }

    private static string EnemyRosterOptionText(string options, string name)
    {
        foreach (string option in options.Split(';'))
        {
            string[] pair = option.Split('=');
            if (pair.Length == 2 && pair[0].Trim() == name && pair[1].Trim().Length > 0) return pair[1].Trim();
        }
        return null;
    }

    private static float EnemyRosterOptionFloat(string options, string name, float fallback, float min, float max)
    {
        foreach (string option in options.Split(';'))
        {
            string[] pair = option.Split('=');
            float value;
            if (pair.Length == 2 && pair[0].Trim() == name
                && float.TryParse(pair[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && value >= min && value <= max) return value;
        }
        return fallback;
    }

    // One non-lethal native hit of 40% max health (HealthHaver clamps at its own minimumHealth, which is how
    // KaliberController gates each head); logged with the health before and after.
    private void EnemyRosterStep(AIActor actor, int index, int step)
    {
        if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) return;
        HealthHaver health = actor.healthHaver;
        float before = health.GetCurrentHealth();
        try
        {
            health.IsVulnerable = true;
            health.ApplyDamage(health.GetMaxHealth() * 0.4f, Vector2.up, "etgm-roster-step", CoreDamageTypes.None,
                DamageCategory.Normal, true);
        }
        catch (Exception) { }
        Log("ROSTER-STEP idx=" + index + " step=" + step + " health=" + before.ToString("0.0", CultureInfo.InvariantCulture)
            + "->" + health.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture) + " tc=" + EnemyRosterClock());
    }

    // #456：走原生 `BehaviorSpeculator.Stun(duration, true)`。上面两行早退条件
    //（Boss / 非脆弱 / ImmuneToStun）是原生自己的门，夹具不绕过——被它们挡掉就记 `skipped`。
    // #456 R1「真实命中」：装备指定枪、用原生 `CombatTick` 走过去开火，直到这一具身上真的
    // 出现 `m_extantStunVFX` 或把它打死。概率、伤害、眩晕时长全部由原生
    // `Projectile.AppliesStun` / `StunApplyChance` / `AppliedStunDuration` 决定，夹具不掷骰。
    private IEnumerator EnemyRosterStunShoot(AIActor actor, int index, string guid)
    {
        if (actor == null || combatPlayer == null || combatPlayer.CurrentGun == null)
        {
            Log("ROSTER-STUNSHOT idx=" + index + " skipped=no-player");
            yield break;
        }
        Gun want = null;
        foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
        {
            Gun candidate = item as Gun;
            if (candidate != null && candidate.PickupObjectId == stunGunPickupId) { want = candidate; break; }
        }
        if (want == null)
        {
            Log("ROSTER-STUNSHOT idx=" + index + " skipped=gun-missing id=" + stunGunPickupId);
            yield break;
        }
        Gun held = combatPlayer.inventory.AddGunToInventory(want, true);
        Log("ROSTER-STUNSHOT-BEGIN idx=" + index + " guid=" + guid + " gun="
            + (held == null ? -1 : held.PickupObjectId) + " name=" + (held == null ? "-" : held.name)
            + " current=" + (combatPlayer.CurrentGun == null ? -1 : combatPlayer.CurrentGun.PickupObjectId)
            + " actorHp=" + actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
            + " tc=" + EnemyRosterClock());
        float until = Time.realtimeSinceStartup + 20f;
        bool sawVfx = false;
        while (Time.realtimeSinceStartup < until)
        {
            CombatTick("roster-stunshot", actor.CenterPosition);
            Vector3 at;
            if (EnemyRosterStunAlive(actor, out at)) { sawVfx = true; break; }
            if (actor.healthHaver == null || actor.healthHaver.IsDead) break;
            yield return null;
        }
        Log("ROSTER-STUNSHOT-END idx=" + index + " sawVfx=" + (sawVfx ? 1 : 0)
            + " dead=" + (actor.healthHaver == null || actor.healthHaver.IsDead ? 1 : 0)
            + " hp=" + (actor.healthHaver == null ? "-"
                : actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture))
            + " shots=" + combatShots + " tc=" + EnemyRosterClock());
    }

    private int stunGunPickupId;

    private void EnemyRosterStun(AIActor actor, int index, float duration)
    {
        if (actor == null || actor.behaviorSpeculator == null)
        {
            Log("ROSTER-STUN idx=" + index + " result=no-speculator");
            return;
        }
        string gate = "-";
        try
        {
            if (actor.healthHaver != null && actor.healthHaver.IsBoss) gate = "boss";
            else if (actor.healthHaver != null && !actor.healthHaver.IsVulnerable) gate = "not-vulnerable";
            else if (actor.behaviorSpeculator.ImmuneToStun) gate = "immune";
        }
        catch (Exception) { }
        if (gate != "-")
        {
            Log("ROSTER-STUN idx=" + index + " result=skipped gate=" + gate);
            return;
        }
        try
        {
            actor.behaviorSpeculator.Stun(duration, true);
            Log("ROSTER-STUN idx=" + index + " result=applied duration="
                + duration.ToString("0.00", CultureInfo.InvariantCulture) + " tc=" + EnemyRosterClock());
        }
        catch (Exception error)
        {
            Log("ROSTER-STUN idx=" + index + " result=threw " + error.GetType().Name + ": " + error.Message);
        }
    }

    // 星环读数：原生把它记在私有 `m_extantStunVFX`（`decompiled/BehaviorSpeculator.cs:58`），
    // 由 `UpdateStunVFX`（`:361-372`）在计时结束时 Despawn 并清空。夹具只读这个字段的存在性
    // 与位置，不自己建环、不碰计时器。
    private static FieldInfo EnemyStunVfxField;

    private bool EnemyRosterStunAlive(AIActor actor, out Vector3 at)
    {
        at = Vector3.zero;
        if (actor == null || actor.behaviorSpeculator == null) return false;
        if (EnemyStunVfxField == null)
            EnemyStunVfxField = AccessTools.Field(typeof(BehaviorSpeculator), "m_extantStunVFX");
        if (EnemyStunVfxField == null) return false;
        try
        {
            tk2dSpriteAnimator vfx = EnemyStunVfxField.GetValue(actor.behaviorSpeculator) as tk2dSpriteAnimator;
            if (vfx == null) return false;
            at = vfx.transform.position;
            return true;
        }
        catch (Exception) { return false; }
    }

    private void EnemyRosterStunSample(AIActor actor, string guid, int index, string who)
    {
        Vector3 at;
        bool alive = EnemyRosterStunAlive(actor, out at);
        string key = who + ":" + index;
        if (alive && !enemyRosterStunSeen.Contains(key))
        {
            enemyRosterStunSeen.Add(key);
            // R1 要「同归属、附着/高度及顶部位置」：一起记环的名字、父节点、以及它相对这具实体的
            // 垂直偏移。父节点名能回答「挂在哪」，偏移能回答「是不是头顶」。
            string vfxName = "-", parentName = "-";
            float dy = 0f;
            try
            {
                tk2dSpriteAnimator vfx = EnemyStunVfxField.GetValue(actor.behaviorSpeculator) as tk2dSpriteAnimator;
                if (vfx != null)
                {
                    vfxName = vfx.gameObject.name;
                    parentName = vfx.transform.parent == null ? "<none>" : vfx.transform.parent.name;
                    dy = at.y - actor.transform.position.y;
                }
            }
            catch (Exception) { }
            Log("ROSTER-STUN-VFX who=" + who + " idx=" + index + " guid=" + guid + " state=up"
                + " at=" + at.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                + at.y.ToString("0.00", CultureInfo.InvariantCulture)
                + " name=" + vfxName + " parent=" + parentName
                + " dy=" + dy.ToString("0.00", CultureInfo.InvariantCulture)
                + " tc=" + EnemyRosterClock());
        }
        else if (!alive && enemyRosterStunSeen.Contains(key) && !enemyRosterStunGone.Contains(key))
        {
            enemyRosterStunGone.Add(key);
            Log("ROSTER-STUN-VFX who=" + who + " idx=" + index + " guid=" + guid + " state=down"
                + " tc=" + EnemyRosterClock());
        }
    }

    private readonly HashSet<string> enemyRosterStunSeen = new HashSet<string>();
    private readonly HashSet<string> enemyRosterStunGone = new HashSet<string>();

    // #456：产品副本表里每一具的 `m_extantStunVFX`。主机侧调它读的是**主机进程内**的副本，
    // 客机侧调它读的是客机自己的副本；`who=` 前缀区分二者，否则「主机进程里那份副本有环」
    // 会被读成「客机看到了」。客机这一侧回答的是「产品的状态/星环通道有没有把环带过来」，
    // 不是「客机会不会自己造环」。
    // #456 客机侧：产品的星环**不是**原生 `m_extantStunVFX`（那个字段只在权威端有值），
    // 而是接收端自己建的 `enemyStatusVfxByEntity[id].stunVfx`（`EtgMultiplayerEnemyStatus.cs:578`
    // 的 `PlayEffectOnActor("Global VFX/VFX_Stun")`）。所以客机这一侧必须读产品自己的表，
    // 读原生字段永远读到 null——第一版就是这么错位的。
    private void EnemyRosterStunSampleProduct()
    {
        IDictionary table = null;
        try { table = Field<IDictionary>("enemyStatusVfxByEntity"); }
        catch (Exception) { return; }
        if (table == null) return;
        foreach (DictionaryEntry entry in table)
        {
            GameObject vfx = null;
            try { vfx = Member<GameObject>(entry.Value, "stunVfx"); }
            catch (Exception) { vfx = null; }
            bool alive = vfx != null;
            Vector3 at = alive ? vfx.transform.position : Vector3.zero;
            string key = "product:" + entry.Key;
            if (alive && !enemyRosterStunSeen.Contains(key))
            {
                enemyRosterStunSeen.Add(key);
                Log("ROSTER-STUN-VFX who=product role=" + role + " id=" + entry.Key + " state=up"
                    + " at=" + at.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                    + at.y.ToString("0.00", CultureInfo.InvariantCulture)
                    + " name=" + vfx.name
                    + " parent=" + (vfx.transform.parent == null ? "<none>" : vfx.transform.parent.name)
                    + " tc=" + EnemyRosterClock());
            }
            else if (!alive && enemyRosterStunSeen.Contains(key) && !enemyRosterStunGone.Contains(key))
            {
                enemyRosterStunGone.Add(key);
                Log("ROSTER-STUN-VFX who=product role=" + role + " id=" + entry.Key + " state=down"
                    + " tc=" + EnemyRosterClock());
            }
        }
    }

    private void EnemyRosterStunSampleReplica()
    {
        IDictionary states = null;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { return; }
        if (states == null) return;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = null;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { actor = null; }
            if (actor == null) continue;
            string guid = null;
            try { guid = Member<string>(entry.Value, "guid"); }
            catch (Exception) { guid = null; }
            Vector3 at;
            bool alive = EnemyRosterStunAlive(actor, out at);
            string key = "replica:" + entry.Key;
            if (alive && !enemyRosterStunSeen.Contains(key))
            {
                enemyRosterStunSeen.Add(key);
                Log("ROSTER-STUN-VFX who=replica role=" + role + " id=" + entry.Key + " guid=" + (guid ?? "-")
                    + " state=up at=" + at.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                    + at.y.ToString("0.00", CultureInfo.InvariantCulture));
            }
            else if (!alive && enemyRosterStunSeen.Contains(key) && !enemyRosterStunGone.Contains(key))
            {
                enemyRosterStunGone.Add(key);
                Log("ROSTER-STUN-VFX who=replica role=" + role + " id=" + entry.Key + " guid=" + (guid ?? "-")
                    + " state=down");
            }
        }
    }

    private static Vector2 EnemyRosterSidePoint(RoomHandler room, PlayerController player, string side, AIActor prefab)    {
        Vector2 offset = side == "N" ? Vector2.up : side == "S" ? -Vector2.up : side == "E" ? Vector2.right : -Vector2.right;
        Vector2 wanted = player.CenterPosition + offset * EnemyRosterSideDistance;
        IntVector2? cell = null;
        try { cell = room.GetNearestAvailableCell(wanted, prefab.Clearance, CellTypes.FLOOR); }
        catch (Exception) { cell = null; }
        return cell.HasValue ? cell.Value.ToCenterVector2() : wanted;
    }

    // #432 R1：草叉 336 + 协同 337 → 原生 TransformGunSynergyProcessor 自己变成 722（绿火弹）。
    // 协同是产品的公开数据（`PlayerStats.ActiveCustomSynergies`），变身由原生处理器在它自己的
    // Update 里做；夹具不直接给 722，也不用 GunForme 手切。之后用原生 CombatTick 开火。
    private IEnumerator EnemyRosterGreenFireShoot(AIActor actor, int index, string guid, bool direct)
    {
        if (actor == null || combatPlayer == null)
        {
            Log("ROSTER-GREENSHOT idx=" + index + " skipped=no-player");
            yield break;
        }
        // 336（普通草叉）装上去只是为了让玩家「持有一件」，真正开火要的是 722。
        // 原生协同要求两把都在手（`SynergyIsAvailable` 按 `PlayerHasPickup` 判 `MandatoryGunIDs`），
        // 所以两把都装，让原生 `TransformGunSynergyProcessor` 自己决定要不要变身。
        Gun pitchfork = null;
        Gun synergy = null;
        foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
        {
            Gun candidate = item as Gun;
            if (candidate == null) continue;
            if (candidate.PickupObjectId == 336) pitchfork = candidate;
            else if (candidate.PickupObjectId == 722) synergy = candidate;
        }
        if (direct)
        {
            // 直接装 722：绕开协同入口，只回答「722 的绿火弹能不能打出来、两端有没有绿火」。
            if (synergy == null)
            {
                Log("ROSTER-GREENSHOT idx=" + index + " skipped=gun722-missing");
                yield break;
            }
        }
        else if (pitchfork == null)
        {
            Log("ROSTER-GREENSHOT idx=" + index + " skipped=gun336-missing");
            yield break;
        }
        Gun held = combatPlayer.inventory.AddGunToInventory(direct ? synergy : pitchfork, true);
        // 协同那条路要两把都在手，原生 `SynergyIsAvailable` 才认（`PlayerHasPickup` 逐把查）。
        if (!direct && synergy != null) combatPlayer.inventory.AddGunToInventory(synergy, true);
        int beforeGun = combatPlayer.CurrentGun == null ? -1 : combatPlayer.CurrentGun.PickupObjectId;
        if (combatPlayer.stats != null
            && !combatPlayer.stats.ActiveCustomSynergies.Contains(CustomSynergyType.PITCHPERFECT))
            combatPlayer.stats.ActiveCustomSynergies.Add(CustomSynergyType.PITCHPERFECT);
        Log("ROSTER-GREENSHOT-BEGIN idx=" + index + " guid=" + guid
            + " gun336=" + (held == null ? -1 : held.PickupObjectId)
            + " current=" + beforeGun
            + " synergy=" + (combatPlayer.HasActiveBonusSynergy(CustomSynergyType.PITCHPERFECT) ? 1 : 0)
            + " actorHp=" + actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
            + " tc=" + EnemyRosterClock());
        // 让原生自己重算协同（装备变了，`RebuildSynergies` 会按 `PlayerHasPickup` 重列）。
        try
        {
            if (GameManager.Instance != null && GameManager.Instance.SynergyManager != null)
                GameManager.Instance.SynergyManager.RebuildSynergies(combatPlayer, null);
        }
        catch (Exception error)
        {
            Log("ROSTER-GREENSHOT idx=" + index + " rebuild-failed=" + error.GetType().Name);
        }
        // 处理器在自己的 Update 里变身；等它变成 722 再开火。
        float transformUntil = Time.realtimeSinceStartup + 5f;
        while (Time.realtimeSinceStartup < transformUntil)
        {
            if (combatPlayer.CurrentGun != null && combatPlayer.CurrentGun.PickupObjectId == 722) break;
            yield return null;
        }
        Log("ROSTER-GREENSHOT-TRANSFORM idx=" + index + " gun="
            + (combatPlayer.CurrentGun == null ? -1 : combatPlayer.CurrentGun.PickupObjectId)
            + " name=" + (combatPlayer.CurrentGun == null ? "-" : combatPlayer.CurrentGun.name)
            + " tc=" + EnemyRosterClock());
        // 没变过身就别开火：用普通草叉打死目标既拿不到绿火，也毁掉这一窗（上一轮 21 发打死）。
        bool transformed = combatPlayer.CurrentGun != null && combatPlayer.CurrentGun.PickupObjectId == 722;
        float until = Time.realtimeSinceStartup + (transformed ? 20f : 0f);
        while (Time.realtimeSinceStartup < until)
        {
            CombatTick("roster-greenshot", actor.CenterPosition);
            if (actor.healthHaver == null || actor.healthHaver.IsDead) break;
            // 只要「这一具身上已经有绿火」就停火：继续打会打死它，R1 要的是绿火自己烧完。
            // 判据用产品的位（客机侧才有值），所以这里改成看主机的原生 effect。
            if (actor.GetEffect("green_fire") != null) break;
            yield return null;
        }
        Log("ROSTER-GREENSHOT-END idx=" + index + " green=" + (EnemyRosterGreenFireActive() ? 1 : 0)
            + " dead=" + (actor.healthHaver == null || actor.healthHaver.IsDead ? 1 : 0)
            + " hp=" + (actor.healthHaver == null ? "-"
                : actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture))
            + " shots=" + combatShots + " tc=" + EnemyRosterClock());
    }

    // 主机侧：原生 `GetEffect("green_fire")` 本身在不在。用来回答「客机一直 green=True
    // 是主机一直在发，还是主机早停了而客机没跟」。
    private readonly Dictionary<int, string> greenHostLog = new Dictionary<int, string>();

    private void EnemyRosterGreenFireHost(AIActor actor, int index)
    {
        if (actor == null) return;
        GameActorEffect effect = actor.GetEffect("green_fire");
        GameActorFireEffect fire = effect as GameActorFireEffect;
        string state = effect == null ? "none" : ("present green=" + (fire != null && fire.IsGreenFire ? 1 : 0));
        string seen;
        if (greenHostLog.TryGetValue(index, out seen) && seen == state) return;
        greenHostLog[index] = state;
        Log("ROSTER-GREEN-HOST idx=" + index + " " + state
            + " hp=" + actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
            + " tc=" + EnemyRosterClock());
    }

    // 产品自己那一位：`StatusGreenFireBit` 由 `GetEffect("green_fire")` 得来，不是夹具猜的。
    private bool EnemyRosterGreenFireActive()
    {
        IDictionary table = null;
        try { table = Field<IDictionary>("enemyStatusVfxByEntity"); }
        catch (Exception) { return false; }
        if (table == null) return false;
        foreach (DictionaryEntry entry in table)
            if (CrystalText(entry.Value, "greenFire") == "True") return true;
        return false;
    }

    private void EnemyRosterGreenFireSample(string guid, int index)
    {
        IDictionary table = null;
        try { table = Field<IDictionary>("enemyStatusVfxByEntity"); }
        catch (Exception) { return; }
        if (table == null) return;
        foreach (DictionaryEntry entry in table)
        {
            string red = CrystalText(entry.Value, "redFire");
            string green = CrystalText(entry.Value, "greenFire");
            string ge = CrystalText(entry.Value, "greenEmberCounter");
            string gf = CrystalText(entry.Value, "greenFlameCounter");
            string re = CrystalText(entry.Value, "emberCounter");
            string rf = CrystalText(entry.Value, "flameCounter");
            string key = "green:" + entry.Key;
            string row = "red=" + red + " green=" + green
                + " greenEmber=" + ge + " greenFlame=" + gf
                + " redEmber=" + re + " redFlame=" + rf;
            string seen;
            if (greenFireLog.TryGetValue(key, out seen) && seen == row) continue;
            greenFireLog[key] = row;
            Log("ROSTER-GREEN who=" + role + " idx=" + index + " guid=" + guid + " id=" + entry.Key
                + " " + row + " tc=" + EnemyRosterClock());
        }
    }

    private readonly Dictionary<string, string> greenFireLog = new Dictionary<string, string>();
    // #448 R1：真实 Dog 同伴 + 506 鲁特琴。同伴用原生 `CompanionController.Initialize(player)`
    // 认主，头顶标由原生 `CompanionController.Update` 按 `CurrentGun.LuteCompanionBuffActive`
    // （`Gun.cs:667` = `IsLuteCompanionBuff && IsFiring`）自己 `PlayEffectOnActor` 造，
    // 夹具不开火以外的任何一步。
    private bool luteCompanionReady;
    private CompanionController luteCompanion;
    // R1 剩下的三项：`lutewalk` 让持琴的玩家走起来（标要随同伴移动）；
    // `lutepulse` 把按住改成两段短按（扣→松→扣→松），验的是「停止开火即消失、再开又出现」；
    // `luteclient` 让**客机**持琴持 Dog，主机侧改读产品代理——覆盖「主客轮换持有者」。
    private bool luteWalk, lutePulse, luteClientMode;
    // R2 的「根生灭不残留标」：驻留 85% 时把 Dog 销毁，之后继续读标。
    private bool luteRetire;
    private bool luteRetired;
    // R2 的「orbitals/hover 不误产」：同一端再挂一个**真实**轨道道具，
    // 看产品会不会在 orbital 代理上也点出鲁特增益标。
    private bool luteOrbital;
    private float luteNextPulseAt;
    private bool lutePulseHeld;
    private int luteWalkDir = 1;

    private void EnemyRosterLuteShoot(AIActor actor, int index, string guid)
    {
        // `actor` 只在主机侧用（那具陪练敌人）；轮换窗口（客机持琴）传 null 是合法的，
        // 真正需要的只有**本端玩家**。`combatPlayer` 是 floor-progression 在主机侧设的，
        // 客机侧没有，所以这里统一取本端 `PrimaryPlayer`。
        PlayerController luteOwner = combatPlayer != null
            ? combatPlayer : (GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer);
        if (luteOwner == null)
        {
            Log("ROSTER-LUTE idx=" + index + " skipped=no-player");
            return;
        }
        // 按原生 `CompanionItem.CreateCompanion`（`decompiled/CompanionItem.cs:81-88`）的同一串：
        // Instantiate(Dog prefab) → GetOrAddComponent<CompanionController> → Initialize(owner)
        // → 注册 ghost collision。夹具不调用 `CompanionItem` 本身（那要一份 item 存档），
        // 但走的还是这一串原生调用，不是自己拼一个假同伴。
        const string dogGuid = "c07ef60ae32b404f99e294a6f9acba75";
        AIActor dogPrefab = EnemyDatabase.GetOrLoadByGuid(dogGuid);
        if (dogPrefab == null)
        {
            Log("ROSTER-LUTE idx=" + index + " skipped=dog-prefab-missing");
            return;
        }
        GameObject dogObject = UnityEngine.Object.Instantiate(dogPrefab.gameObject,
            luteOwner.transform.position + new Vector3(1.125f, -0.3125f, 0f), Quaternion.identity);
        CompanionController companion = dogObject.GetOrAddComponent<CompanionController>();
        try { companion.Initialize(luteOwner); }
        catch (Exception error)
        {
            Log("ROSTER-LUTE idx=" + index + " init-failed=" + error.GetType().Name + ":" + error.Message);
            return;
        }
        if (companion.specRigidbody != null)
            PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(companion.specRigidbody);
        luteCompanion = companion;
        luteCompanionReady = true;
        // 之后所有采样都看这一具 Dog，而不是 roster 的陪练敌人。
        actor = dogObject.GetComponent<AIActor>();
        Gun lute = null;
        foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
        {
            Gun candidate = item as Gun;
            if (candidate != null && candidate.PickupObjectId == 506) { lute = candidate; break; }
        }
        if (lute == null)
        {
            Log("ROSTER-LUTE idx=" + index + " skipped=gun506-missing");
            return;
        }
        Gun held = luteOwner.inventory.AddGunToInventory(lute, true);
        Log("ROSTER-LUTE-BEGIN idx=" + index + " guid=" + guid
            + " dog=" + (actor != null ? actor.name : dogObject.name)
            + " gun=" + (held == null ? -1 : held.PickupObjectId) + " name=" + (held == null ? "-" : held.name)
            + " isLute=" + (luteOwner.CurrentGun != null && luteOwner.CurrentGun.IsLuteCompanionBuff ? 1 : 0)
            + " companionOwner=" + (EnemyRosterCompanionOwner(companion) == luteOwner ? 1 : 0)
            + " tc=" + EnemyRosterClock());
        if (luteOrbital)
        {
            // 扫数据库找一个**真实**的 `PlayerOrbitalItem`（不硬编码 id），
            // 用原生 `PlayerController.AcquirePassiveItemPrefabDirectly` 挂上——
            // 它会走 `PlayerOrbitalItem` 自己的 `Pickup`，把 orbital 加进 `owner.orbitals`。
            PassiveItem orbitalItem = null;
            foreach (PickupObject candidate in PickupObjectDatabase.Instance.Objects)
            {
                PlayerOrbitalItem orbital = candidate as PlayerOrbitalItem;
                if (orbital != null && orbital.OrbitalPrefab != null) { orbitalItem = orbital; break; }
            }
            if (orbitalItem != null)
            {
                luteOwner.AcquirePassiveItemPrefabDirectly(orbitalItem);
                Log("ROSTER-LUTE-ORBITAL item=" + orbitalItem.name + " id=" + orbitalItem.PickupObjectId
                    + " orbitals=" + (luteOwner.orbitals == null ? -1 : luteOwner.orbitals.Count)
                    + " tc=" + EnemyRosterClock());
            }
            else Log("ROSTER-LUTE-ORBITAL skipped=no-orbital-item");
        }
        // 原生扳机：`Gun.IsFiring` 就是 `m_isCurrentlyFiring`，只有真的按住才会置位。
        CombatTrigger(true);
    }

    // #446 R1：真实君坎同伴 + 主玩家左右来回走。
    // 同伴按原生 `CompanionItem.CreateCompanion`（`decompiled/CompanionItem.cs:75-88`）的同一串生成；
    // 左右朝向与 clip 由原生 `AIAnimator`（`:1013` 选朝向、`:1121` 选 clip）自己决定。
    private const string KnightCompanionGuid = "c6c8e59d0f5d41969c74e802c9d67d07";
    private CompanionController knightCompanion;
    // 轮换窗口：主机不持君坎，只观察产品在它这边建出来的客机代理。
    private bool knightObserveProxy;
    private bool knightRetire;
    private bool knightRetired;
    private float knightNextTurnAt;
    private int knightDirection = 1;

    private void EnemyRosterKnightSpawn(PlayerController player)
    {
        if (player == null) { Log("ROSTER-KNIGHT skipped=no-player"); return; }
        AIActor prefab = EnemyDatabase.GetOrLoadByGuid(KnightCompanionGuid);
        if (prefab == null) { Log("ROSTER-KNIGHT skipped=prefab-missing"); return; }
        GameObject obj = UnityEngine.Object.Instantiate(prefab.gameObject,
            player.transform.position + new Vector3(1.125f, -0.3125f, 0f), Quaternion.identity);
        knightCompanion = obj.GetOrAddComponent<CompanionController>();
        knightCompanion.Initialize(player);
        if (knightCompanion.specRigidbody != null)
            PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(knightCompanion.specRigidbody);
        Log("ROSTER-KNIGHT-SPAWN name=" + obj.name
            + " owner=" + (EnemyRosterCompanionOwner(knightCompanion) == player ? 1 : 0)
            + " tc=" + EnemyRosterClock());
    }

    // 让主玩家左右来回走：同伴的跟随行为会比 `CombatTrigger` 更自然地触发左右 clip 交替。
    private void EnemyRosterKnightWalk(PlayerController player, float started, float dwell)
    {
        if (player == null || knightCompanion == null) return;
        // 原生 `PlayerController.ForceMoveToPoint`（`:7920`）：真的走过去（不是传送），
        // 这样同伴的跟随行为才会切左右 clip。左右交替给目标点。
        float now = Time.realtimeSinceStartup;
        if (now < knightNextTurnAt) return;
        knightNextTurnAt = now + 2.5f;
        knightDirection = -knightDirection;
        Vector2 target = player.CenterPosition + new Vector2(knightDirection * 4f, 0f);
        try { player.ForceMoveToPoint(target, 0f, 2.2f); }
        catch (Exception error)
        {
            Log("ROSTER-KNIGHT move-failed=" + error.GetType().Name);
        }
    }

    // 两端同一具：主机读它自己的 CompanionController 那具 AIActor，
    // 客机读产品 `companionProxies` 里的代理。
    private readonly Dictionary<string, string> knightLogged = new Dictionary<string, string>();
    // R1 的「及画面」：每种 clip **第一次**出现时各拍一张，两端都拍，
    // 好让「字段一致」与「看起来一致」是两份独立证据。同一 clip 只拍一次（不刷屏）。
    private readonly Dictionary<string, string> knightShot = new Dictionary<string, string>();

    private void EnemyRosterKnightSample(int index)
    {
        string row;
        // 两种窗口两种读法：
        //   · 默认（主机持）：主机读自己本地那具 `knightCompanion`，客机读产品代理；
        //   · 轮换（`knightclient`，客机持）：客机读自己本地那具，主机读产品代理。
        // 判据全是「持有端读本地、观察端读代理」，不会两端都读同一类对象。
        bool readLocal = knightObserveProxy ? role == "B" : role == "A";
        // 收回（`knightretire`）之后本地那一具已经不在了，之后一律读产品代理——
        // R2 要看的正是「观察端在源消失后多久把代理退役」。
        if (readLocal && knightRetired) readLocal = false;
        if (readLocal)
        {
            if (knightCompanion == null) return;
            AIActor actor = knightCompanion.aiActor;
            if (actor == null) return;
            // `CurrentFrame` 在还没有 clip 时会 NRE（`tk2dSpriteAnimator.get_CurrentFrame`），
            // 所以帧号只在 clip 存在时读。
            bool hasClip = actor.spriteAnimator != null && actor.spriteAnimator.CurrentClip != null;
            // clip 索引：客机侧解析出的是 `proxy.clips[wireClip]`，而**有些条目没有名字**
            //（`r9` 实测客机 `clip=101` 但 `clipName=none`），只按名字配不上。
            // 这里报主机本地 Library 里的下标，让两端能按同一索引对齐。
            int clipIndex = -1, clipFrames = -1;
            if (hasClip && actor.spriteAnimator.Library != null && actor.spriteAnimator.Library.clips != null)
            {
                tk2dSpriteAnimationClip[] hostClips = actor.spriteAnimator.Library.clips;
                for (int c = 0; c < hostClips.Length; c++)
                    if (ReferenceEquals(hostClips[c], actor.spriteAnimator.CurrentClip)) { clipIndex = c; break; }
                clipFrames = actor.spriteAnimator.CurrentClip.frames != null
                    ? actor.spriteAnimator.CurrentClip.frames.Length : -1;
            }
            row = "clip=" + (hasClip ? actor.spriteAnimator.CurrentClip.name : "-")
                + " clipIdx=" + clipIndex + " clipFrames=" + clipFrames
                + " frame=" + (hasClip ? actor.spriteAnimator.CurrentFrame : -1)
                + " flip=" + (actor.sprite != null && actor.sprite.FlipX ? 1 : 0)
                + " at=" + EnemyRosterVec(actor.CenterPosition);
        }
        else
        {
            // 客机：产品代理上的 sprite。
            IDictionary outer = null;
            try { outer = Field<IDictionary>("companionProxies"); }
            catch (Exception) { return; }
            if (outer == null) return;
            string best = null;
            foreach (DictionaryEntry slot in outer)
            {
                IDictionary inner = slot.Value as IDictionary;
                if (inner == null) continue;
                foreach (DictionaryEntry entry in inner)
                {
                    // 按 **guid** 认这一具，不按 itemId：夹具是按 `CompanionItem.CreateCompanion` 的同一串
                    // 直接 Instantiate 的，没经过 `CompanionItem` 本身，所以产品登记时
                    // `MarkLocalCompanion(actor, CompanionKindActor, guid, 0, stamp)`
                    //（`src/EtgMultiplayerCompanions.cs:662`）给的 `itemId` 就是 0，
                    // 客机代理上的 `itemId` 也是 0。上一版按 `itemId == "580"` 过滤，一条都匹配不上。
                    // guid 才是这一具的真实身份（原生 `EnemyGuid`）。
                    if (CrystalText(entry.Value, "guid") != KnightCompanionGuid) continue;
                    // 产品的代理动画器是**故意禁用**的（`EtgMultiplayerCompanions.cs:2027-2029`：原生帧上
                    // 挂着动画事件，不能让本地动画器自己跑），所以 `CurrentClip` 永远是 null。
                    // 读产品自己那对 `proxy.clip` / `proxy.frame`——它们才是驱动 sprite 的真值。
                    GameObject go = CrystalField(entry.Value, "go") as GameObject;
                    tk2dBaseSprite baseSprite = CrystalField(entry.Value, "sprite") as tk2dBaseSprite;
                    if (go == null || baseSprite == null) continue;
                    object clipObj = CrystalField(entry.Value, "clip");
                    tk2dSpriteAnimationClip clip = clipObj as tk2dSpriteAnimationClip;
                    best = "clip=" + (clip != null ? clip.name : "-")
                        + " clipIdx=" + CrystalText(entry.Value, "wireClip")
                        + " clipFrames=" + (clip != null && clip.frames != null ? clip.frames.Length : -1)
                        + " frame=" + CrystalField(entry.Value, "frame")
                        + " flip=" + (baseSprite.FlipX ? 1 : 0)
                        + " at=" + EnemyRosterVec(baseSprite.transform.position);
                    break;
                }
                if (best != null) break;
            }
            if (best == null) return;
            row = best;
        }
        string seen;
        if (knightLogged.TryGetValue(role, out seen) && seen == row) return;
        knightLogged[role] = row;
        Log("ROSTER-KNIGHT who=" + role + " idx=" + index + " " + row + " tc=" + EnemyRosterClock());
        string clipName = row.Substring(row.IndexOf("clip=", StringComparison.Ordinal) + 5);
        clipName = clipName.Substring(0, clipName.IndexOf(' '));
        if (clipName != "-" && !knightShot.ContainsKey(clipName))
        {
            knightShot[clipName] = "1";
            string file = Path.Combine(Path.Combine(output, "roster-knight"),
                clipName + "-" + role + "-tc" + EnemyRosterClock() + ".png");
            CaptureProbeScreenshot(file);
            Log("ROSTER-KNIGHT-SHOT role=" + role + " clip=" + clipName + " file=" + file);
        }
    }

    private static PlayerController EnemyRosterCompanionOwner(CompanionController companion)
    {
        FieldInfo field = typeof(CompanionController).GetField("m_owner",
            BindingFlags.Instance | BindingFlags.NonPublic);
        return field == null ? null : field.GetValue(companion) as PlayerController;
    }

    // 产品 `CompanionProxy.kind` 的数值 → 可读名字（与 `CompanionsWire` 的常量同义）。
    private static string CompanionKindTag(string kind)
    {
        if (kind == "1") return "actor";
        if (kind == "2") return "orbital";
        if (kind == "3") return "orbitalUpgrade";
        if (kind == "4") return "hover";
        return "kind" + kind;
    }

    // #495 R1：给主玩家真实 Rage 物品。`RagePassiveItem.m_isRaged` 由原生自己按
    // DamageMultiplier/Duration 维护（`decompiled/RagePassiveItem.cs:14,50,97`），
    // 夹具只把物品放进背包，不写 `m_isRaged`。
    // 最近的敌人副本位置（只读产品 `enemyStates` 的 actor 坐标）。
    // 本端玩家背包里那个 `RagePassiveItem` 的私有 `m_isRaged`。产品 `LocalRageActive`
    //（`src/EtgMultiplayerMeters.cs:110-126`）读的就是这一个字段，夹具只是把中间量露出来，
    // 好让「隐藏要落在 Rage 生效期内」这件事有个可判的真值，而不是靠固定等待。
    private static bool EnemyRosterRageFlag(PlayerController player)
    {
        if (player == null || player.passiveItems == null) return false;
        FieldInfo flag = typeof(RagePassiveItem).GetField("m_isRaged",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (flag == null) return false;
        for (int i = 0; i < player.passiveItems.Count; i++)
        {
            RagePassiveItem held = player.passiveItems[i] as RagePassiveItem;
            if (held != null && (bool)flag.GetValue(held)) return true;
        }
        return false;
    }

    private void EnemyRosterRageApply(PlayerController player)
    {
        if (player == null) { Log("ROSTER-RAGE skipped=no-player"); return; }
        PickupObject item = PickupObjectDatabase.GetById(353);
        if (item == null) { Log("ROSTER-RAGE skipped=item353-missing"); return; }
        try
        {
            // **必须走 `PassiveItem.Pickup`，不能直接调 `AcquirePassiveItem`**：
            // 后者（`decompiled/PlayerController.cs:5207-5224`）只把物品塞进 `passiveItems`、
            // 刷 UI、重算属性，**从不调用 `item.Pickup(this)`**；而
            // `RagePassiveItem.Pickup`（`decompiled/RagePassiveItem.cs:17-22`）才是订阅
            // `player.OnReceivedDamage` 的地方。前几窗直接调了 `AcquirePassiveItem`，
            // 于是 Rage 挂上了却永远收不到受伤事件 —— `m_isRaged` 恒 false，
            // `meterTable` 的 Rage 位也就一次都没进过（`r9` 实测 `mt=[-----,-----,-,-]`，
            // 而同一窗 `hp` 从 100 掉到 98，证明玩家**真的**挨打了）。
            // 用原生 `AcquirePassiveItemPrefabDirectly`（`decompiled/PlayerController.cs:5194-5205`）：
            // 它自己 `Instantiate` 一份副本、关掉拾取 VFX、再 `Pickup(this)`；
            // 直接对 `PickupObjectDatabase.GetById` 那个 prefab 调 `Pickup` 会去动
            // `unassignedInteractableObjects` / `DeregisterInteractable`，那不是场景实例。
            PassiveItem passive = item.GetComponent<PassiveItem>();
            if (passive == null) { Log("ROSTER-RAGE skipped=not-passive"); return; }
            player.AcquirePassiveItemPrefabDirectly(passive);
            // 直接读玩家背包里那一具的真实类型与私有 `m_isRaged`：产品 `LocalRageActive`
            // （`src/EtgMultiplayerMeters.cs:110-126`）走的也是这条路，夹具只是把它的中间量
            // 打出来，好区分「物品没进背包」与「进了但没订阅/没置位」。
            string bag = "-";
            int rageCount = 0;
            if (player.passiveItems != null)
                for (int i = 0; i < player.passiveItems.Count; i++)
                {
                    PassiveItem held = player.passiveItems[i];
                    if (held == null) continue;
                    if (held is RagePassiveItem) rageCount++;
                }
            System.Reflection.FieldInfo flag = typeof(RagePassiveItem).GetField("m_isRaged",
                BindingFlags.Instance | BindingFlags.NonPublic);
            bool raged = false;
            if (flag != null && player.passiveItems != null)
                for (int i = 0; i < player.passiveItems.Count; i++)
                {
                    RagePassiveItem held = player.passiveItems[i] as RagePassiveItem;
                    if (held != null && (bool)flag.GetValue(held)) { raged = true; break; }
                }
            bag = "bag=" + (player.passiveItems == null ? -1 : player.passiveItems.Count)
                + " rageItems=" + rageCount + " mIsRaged=" + (raged ? 1 : 0)
                + " flagField=" + (flag != null ? 1 : 0)
                + " overhead=" + EnemyRosterRageOverheadVfx(player);
            Log("ROSTER-RAGE-APPLY item=" + item.name + " id=" + item.PickupObjectId
                + " " + bag + " tc=" + EnemyRosterClock());
        }
        catch (Exception error)
        {
            Log("ROSTER-RAGE-APPLY failed=" + error.GetType().Name + ":" + error.Message);
        }
    }

    // #519 S1：`RagePassiveItem.OverheadVFX`（`decompiled/RagePassiveItem.cs:12`）是**物品 prefab
    // 上**的引用，`HandleReceivedDamage`（`:36-38`）用它 `PlayEffectOnActor` 造头顶脸谱。
    // 产品注释（`src/EtgMultiplayerMeters.cs:50`）说「接收端解析不到」，但那指的是协议没发 itemId；
    // 353 只有这一件物品，`GetById(353)` 在夹具里实测可取（`ROSTER-RAGE-APPLY item=Rage id=353`）。
    // 这一行回答的是：**那份 prefab 上到底有没有非空的 OverheadVFX**。资源绑定在 bundle 里，
    // 读源码断不了，只能实测。
    private static string EnemyRosterRageOverheadVfx(PlayerController player)
    {
        if (player == null || player.passiveItems == null) return "-";
        for (int i = 0; i < player.passiveItems.Count; i++)
        {
            RagePassiveItem held = player.passiveItems[i] as RagePassiveItem;
            if (held == null) continue;
            return held.OverheadVFX == null ? "null" : held.OverheadVFX.name;
        }
        return "-";
    }

    // R2「stealth-only 仍发 Rage」：原生隐身入口 `GameActor.SetIsStealthed`
    //（`decompiled/GameActor.cs:278`，`CardboardBoxItem.cs:41` 用的同一条）。
    // 只翻原生开关，不动 renderer / root / `IsVisible`——`PresStealth` 在产品里
    // 只是信息位（`src/EtgMultiplayerPlayerPresentation.cs:37/45`）。
    private void EnemyRosterRageStealth(PlayerController player)
    {
        if (player == null) { Log("ROSTER-RAGE-STEALTH skipped=no-player"); return; }
        player.SetIsStealthed(true, "stealth");
        Log("ROSTER-RAGE-STEALTH stealthed=" + (player.IsStealthed ? 1 : 0)
            + " visible=" + (player.IsVisible ? 1 : 0) + " tc=" + EnemyRosterClock());
    }

    // 用 662 奶酪变身隐藏身体：原生 `CheeseWheelItem`（`decompiled/CheeseWheelItem.cs:30/40/45/47`）
    // 变身期间 `IsVisible=false`，退出恢复。夹具只走它自己的入口把物品给玩家。
    private void EnemyRosterRageHide(PlayerController player)
    {
        if (player == null) return;
        PickupObject item = PickupObjectDatabase.GetById(662);
        if (item == null) { Log("ROSTER-RAGE-HIDE skipped=item662-missing"); return; }
        try
        {
            // 原生入口就是 `PlayerItem.Pickup(player)`（`decompiled/PlayerController.cs:2449` 的同一调用）。
            PlayerItem active = item as PlayerItem;
            if (active == null) { Log("ROSTER-RAGE-HIDE skipped=not-playeritem"); return; }
            // R1 还有一条「**恢复不补隐藏时间**」：662 原生 `duration` 是 10 秒
            //（`decompiled/CheeseWheelItem.cs:7`），而 Rage 只有 3 秒
            //（`decompiled/RagePassiveItem.cs:6`）——按原值跑的话，等恢复时 Rage 早结束了，
            // 看不到"恢复后还该发"的那一段。这里把**这一份**的 `duration` 调短，
            // 让恢复落在 Rage 到期之前；`HandleDuration` 的 `while (m_activeElapsed < m_activeDuration)`
            // 用的就是这个字段，夹具不写 `IsVisible`。
            active.Pickup(player);
            // **`Pickup` 会换对象**：prefab 上没有 `DebrisObject` 时它走
            // `Instantiate(base.gameObject)` 那条（`decompiled/PlayerItem.cs:566-574`），
            // 真正装上的是**副本**。所以 `duration` 必须在 `Pickup` 之后改在**手上那一份**上，
            // 改 prefab 是白改（2026-11-06 `rage495-r14` 就是这么没生效的：隐藏跑满 10 秒）。
            CheeseWheelItem wheel = null;
            if (player.activeItems != null)
                for (int a = 0; a < player.activeItems.Count; a++)
                {
                    PlayerItem held = player.activeItems[a];
                    if (held == null || held.PickupObjectId != 662) continue;
                    wheel = held as CheeseWheelItem;
                    if (wheel != null) break;
                }
            if (wheel != null && rageHideSeconds > 0f) wheel.duration = rageHideSeconds;
            Log("ROSTER-RAGE-HIDE-CFG wheel=" + (wheel != null ? 1 : 0)
                + " want=" + rageHideSeconds.ToString("0.00", CultureInfo.InvariantCulture)
                + " duration=" + (wheel != null
                    ? wheel.duration.ToString("0.00", CultureInfo.InvariantCulture) : "-"));
            // 放进背包还不算用；`PlayerItem.Use`（`:292`）才是玩家按键走的那条，
            // 它内部 `DoEffect`（`:329`）→ `CheeseWheelItem.DoEffect` → `user.IsVisible = false`。
            PlayerItem useTarget = wheel != null ? (PlayerItem)wheel : active;
            float destroyTime;
            useTarget.Use(player, out destroyTime);
            Log("ROSTER-RAGE-HIDE item=" + item.name + " id=" + item.PickupObjectId
                + " visible=" + (player.IsVisible ? 1 : 0) + " tc=" + EnemyRosterClock());
        }
        catch (Exception error)
        {
            Log("ROSTER-RAGE-HIDE failed=" + error.GetType().Name + ":" + error.Message);
        }
    }

    // 读数：玩家可见性 + 产品自己的 Rage 余数/总爆发数。
    // `meterBursts` 混了红火与黑烟，所以真正的判据是**隐藏前后黑烟余数还累不累**：
    // visible 期间 `state.rage` 会持续被扣到 <1，隐藏后不再增长。
    private readonly Dictionary<string, string> rageLogged = new Dictionary<string, string>();
    // `ragehide=秒`：把这一窗 662 的 `CheeseWheelItem.duration` 调成该值，
    // 好让恢复落在 Rage 3 秒到期之前（R1 的「恢复不补隐藏时间」需要这段）。
    private float rageHideSeconds;

    // #519 R1：**本机玩家身上**的原生脸谱（主机持 353 时由原生自己造的那一份）。
    // 原生 `PlayEffectOnActor(..., attached:true)` 会把对象 parent 到角色根，
    // 所以扫子节点里名字带 `VFX_Rage` 的即可。只读，不建不删。
    private static string EnemyRosterSelfFace(PlayerController player)
    {
        if (player == null) return "-";
        // 递归扫：`PlayEffectOnActor(attached:true)` 把对象 parent 到 `GameActor.transform`，
        // 但 `SpawnManager.SpawnVFX` 是池化的，实测直接子节点里找不到（`r3` 全是 `?`）。
        Transform[] all = player.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
            if (all[i] != null && all[i].name.StartsWith("VFX_Rage", StringComparison.Ordinal))
                return all[i].name;
        return "?";
    }

    private static void MeterRage(List<string> parts, int slot, object state)
    {
        // #519：`rageVfx` 是产品新建的头顶脸谱字段（`MeterSparkState.rageVfx`）。
        // `CrystalText` 对 `GameObject` 走 `ToString()` 就是对象名，null 时返回 `-`，
        // 所以客机侧能直接回答「脸谱建没建、建的是不是 VFX_Rage」。
        parts.Add("s" + slot + "=" + CrystalText(state, "rage")
            + "/face:" + CrystalText(state, "rageVfx"));
    }

    private void EnemyRosterRageSample(string phase)
    {
        IDictionary sparks = null;
        try { sparks = Field<IDictionary>("meterSparks"); }
        catch (Exception) { return; }
        if (sparks == null) return;
        // 每一槽都记：主机侧为远端玩家（ghost）发黑烟，slot 不一定是 0。
        List<string> parts = new List<string>();
        foreach (DictionaryEntry entry in sparks)
        {
            MeterRage(parts, Convert.ToInt32(entry.Key), entry.Value);
        }
        string rage = parts.Count == 0 ? "-" : string.Join("|", parts.ToArray());
        string bursts = "-";
        try { bursts = Field<object>("meterBursts").ToString(); } catch (Exception) { bursts = "-"; }
        // **产品门控用的值**：`PresentationFor(slot).visible`（`src/EtgMultiplayerPlayerPresentation.cs:83`），
        // 由 `TickPresentation` 按理由集合 + 0.35s 迟滞每帧写。读本端自己的 `combatPlayer.IsVisible`
        // 是错的对象——那是「我自己的角色」，不是「我为队友那具 ghost 判定的可见性」。
        // 这里按 `remotePresentations` 的每个槽读真实布尔值，字符串形如 `s0=1,s1=0`。
        string present = "-";
        try
        {
            System.Reflection.FieldInfo table = mod == null ? null : mod.GetType().GetField(
                "remotePresentations", BindingFlags.Instance | BindingFlags.NonPublic);
            System.Collections.IDictionary map = table == null ? null
                : table.GetValue(mod) as System.Collections.IDictionary;
            if (map != null)
            {
                List<string> bits = new List<string>();
                foreach (System.Collections.DictionaryEntry entry in map)
                {
                    object state = entry.Value;
                    if (state == null) continue;
                    FieldInfo vis = state.GetType().GetField("visible");
                    if (vis == null) continue;
                    bits.Add("s" + entry.Key + "=" + ((bool)vis.GetValue(state) ? 1 : 0));
                }
                present = bits.Count == 0 ? "none" : string.Join(",", bits.ToArray());
            }
            else present = "no-map";
        }
        catch (Exception error) { present = "err:" + error.GetType().Name; }
        bool visible = combatPlayer != null && combatPlayer.IsVisible;
        // 四窗都在猜「玩家到底有没有挨打」，没人量过。两条都必须有：
        //   hp=本端玩家当前/最大血（低于满血就说明真被打了，`EnemyRosterKeepPlayersAlive`
        //      只在 <50% 时回满，所以中途掉血看得到）；
        //   mt=产品自己的权威位表（`meterTable.Describe()`，主机侧是权威表、客机侧是镜像表）——
        //      `rage=-` 只能说明**没发烟**，`mt` 才能区分「位没到」与「位到了但没发」。
        string hp = "-";
        PlayerController self = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (self != null && self.healthHaver != null)
            hp = self.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
                + "/" + self.healthHaver.GetMaxHealth().ToString("0.0", CultureInfo.InvariantCulture);
        // `DescribeMeterAuthority` 是**产品实例上的私有方法**（`src/EtgMultiplayerMeters.cs:281`），
        // 反射调它而不是自己重建位表 —— 同一份 `meterTable.Describe()`，不会两边各读一半。
        string meters = "-";
        try
        {
            System.Reflection.MethodInfo describe = mod == null ? null : mod.GetType().GetMethod(
                "DescribeMeterAuthority", BindingFlags.Instance | BindingFlags.NonPublic);
            meters = describe == null ? "no-method" : (string)describe.Invoke(mod, null);
        }
        catch (Exception error) { meters = "err:" + error.GetType().Name; }
        // 本端玩家自己背包里的 `m_isRaged`（产品采集读的就是它）。
        bool selfRaged = false;
        try
        {
            System.Reflection.FieldInfo flag = typeof(RagePassiveItem).GetField("m_isRaged",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (flag != null && self != null && self.passiveItems != null)
                for (int i = 0; i < self.passiveItems.Count; i++)
                {
                    RagePassiveItem held = self.passiveItems[i] as RagePassiveItem;
                    if (held != null && (bool)flag.GetValue(held)) { selfRaged = true; break; }
                }
        }
        catch (Exception) { }
        string row = "phase=" + phase + " visible=" + (visible ? 1 : 0) + " present=" + present
            + " selfFace=" + EnemyRosterSelfFace(combatPlayer)
            + " stealth=" + (combatPlayer != null && combatPlayer.IsStealthed ? 1 : 0)
            + " hp=" + hp + " raged=" + (selfRaged ? 1 : 0) + " mt=" + meters
            + " rage=" + rage + " bursts=" + bursts + " slots=" + sparks.Count;
        string seen;
        if (rageLogged.TryGetValue(role, out seen) && seen == row) return;
        rageLogged[role] = row;
        Log("ROSTER-RAGE who=" + role + " " + row + " tc=" + EnemyRosterClock());
    }

    private static string CrystalText(object owner, string name)
    {
        if (owner == null) return "-";
        FieldInfo field = owner.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field == null) return "-";
        object value = field.GetValue(owner);
        return value == null ? "-" : value.ToString();
    }

    // #434 R1/R2：装备指定枪（223=Cold45 / 626=Elimentaler）、用原生 `CombatTick` 走过去开火。
    // 冻结/奶酪的门限、三类晶体的随机挑选、生成位置全由原生
    // `GameActorFreezeEffect` / `GameActorCheeseEffect` 决定，夹具不掷骰、不造晶体。
    private IEnumerator EnemyRosterCrystalShoot(AIActor actor, int index, string guid, int pickupId)
    {
        if (actor == null || combatPlayer == null)
        {
            Log("ROSTER-CRYSTALSHOT idx=" + index + " skipped=no-player");
            yield break;
        }
        Gun want = null;
        foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
        {
            Gun candidate = item as Gun;
            if (candidate != null && candidate.PickupObjectId == pickupId) { want = candidate; break; }
        }
        if (want == null)
        {
            Log("ROSTER-CRYSTALSHOT idx=" + index + " skipped=gun-missing id=" + pickupId);
            yield break;
        }
        Gun held = combatPlayer.inventory.AddGunToInventory(want, true);
        Log("ROSTER-CRYSTALSHOT-BEGIN idx=" + index + " guid=" + guid + " gun="
            + (held == null ? -1 : held.PickupObjectId) + " name=" + (held == null ? "-" : held.name)
            + " actorHp=" + actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
            + " frozen=" + (actor.IsFrozen ? 1 : 0) + " cheezen=" + (actor.IsCheezen ? 1 : 0)
            + " tc=" + EnemyRosterClock());
        float until = Time.realtimeSinceStartup + 25f;
        while (Time.realtimeSinceStartup < until)
        {
            CombatTick("roster-crystalshot", actor.CenterPosition);
            if (actor.healthHaver == null || actor.healthHaver.IsDead) break;
            // 晶体出现就停火：继续打会把这一具打死，R1 要求「敌仍活」。
            if (EnemyRosterCrystalCount() > 0) break;
            yield return null;
        }
        Log("ROSTER-CRYSTALSHOT-END idx=" + index + " crystals=" + EnemyRosterCrystalCount()
            + " dead=" + (actor.healthHaver == null || actor.healthHaver.IsDead ? 1 : 0)
            + " hp=" + (actor.healthHaver == null ? "-"
                : actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture))
            + " frozen=" + (actor.IsFrozen ? 1 : 0) + " cheezen=" + (actor.IsCheezen ? 1 : 0)
            + " shots=" + combatShots + " tc=" + EnemyRosterClock());
    }

    // 这一具在产品 `enemyStates` 里的 wire id；找不到返回 -1（那样的晶体不认领）。
    private int EnemyRosterWireId(AIActor actor)
    {
        if (actor == null) return -1;
        IDictionary states = null;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { return -1; }
        if (states == null) return -1;
        foreach (DictionaryEntry entry in states)
        {
            AIActor other = CrystalField(entry.Value, "actor") as AIActor;
            if (other == actor) return Convert.ToInt32(entry.Key);
        }
        return -1;
    }

    private static object CrystalField(object owner, string name)
    {
        if (owner == null) return null;
        FieldInfo field = owner.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field == null ? null : field.GetValue(owner);
    }

    // 主机侧：产品在 `statusCrystalHost` 里登记的每颗晶体（key 是晶体 GameObject）。
    private Dictionary<string, string> crystalLogged = new Dictionary<string, string>();
    // `CheeseAmount` 每次变化才写一行，避免每帧刷屏。
    private Dictionary<int, string> crystalCheeseLogged = new Dictionary<int, string>();
    // 晶体阶段（`Attached`/`Debris`/`Gone`）：`DestroyCrystals` 不销毁晶体，
    // 它把晶体移出实体、加 `DebrisObject` 并 `Trigger`（`GameActorCheeseEffect.cs:283/310`），
    // 所以「自然解除」在原生里的表现是**阶段翻转**，不是对象消失。
    private Dictionary<string, string> crystalPhase = new Dictionary<string, string>();

    private int EnemyRosterCrystalCount()
    {
        IDictionary table = null;
        try { table = Field<IDictionary>("statusCrystalHost"); }
        catch (Exception) { return 0; }
        return table == null ? 0 : table.Count;
    }

    private void EnemyRosterCrystalSampleHost(AIActor actor, string guid, int index)
    {
        IDictionary table = null;
        try { table = Field<IDictionary>("statusCrystalHost"); }
        catch (Exception) { return; }
        if (table == null) return;
        // 按产品的 `record.enemyId` 认领：parent 关系会随解冻脱落变化，用它判归属会在下一帧
        // 把同一具自己的晶体判成别人的（第一版就这么错的，6 颗全在 1 帧内被报 gone）。
        int myId = EnemyRosterWireId(actor);
        List<string> alive = new List<string>();
        foreach (DictionaryEntry entry in table)
        {
            GameObject instance = entry.Key as GameObject;
            if (instance == null) continue;
            object rec0 = CrystalField(entry.Value, "record");
            if (myId >= 0 && CrystalText(rec0, "enemyId") != myId.ToString()) continue;
            Transform parent = instance.transform.parent;
            object rec = rec0;
            string res = CrystalText(rec, "resource");
            // `record.instance` 是晶体创建时分配一次的身份；`sequence` 每条记录都会重编
            // （产品每 50ms 重采一次 `CaptureStatusCrystal`），拿它当键会让每颗晶体
            // 每 50ms 被判成「新晶体 + 上颗消失」。
            string seq = CrystalText(rec, "instance");
            string key = "host:" + seq;
            string phase = CrystalText(rec, "phase");
            string knownPhase;
            if (crystalLogged.ContainsKey(key))
            {
                alive.Add(key);
                if (crystalPhase.TryGetValue(key, out knownPhase) && knownPhase != phase)
                {
                    crystalPhase[key] = phase;
                    Log("ROSTER-CRYSTAL who=host idx=" + index + " seq=" + seq
                        + " phase=" + knownPhase + "->" + phase
                        + " tc=" + EnemyRosterClock());
                }
                continue;
            }
            crystalLogged[key] = res;
            Vector3 at = instance.transform.position;
            Log("ROSTER-CRYSTAL who=host idx=" + index + " guid=" + guid
                + " res=" + res + " seq=" + seq
                + " at=" + at.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                + at.y.ToString("0.00", CultureInfo.InvariantCulture)
                + " dy=" + (actor == null ? "-"
                    : (at.y - actor.transform.position.y).ToString("0.00", CultureInfo.InvariantCulture))
                + " activeSelf=" + (instance.activeSelf ? 1 : 0)
                + " parent=" + (parent == null ? "<none>" : parent.name)
                + " tc=" + EnemyRosterClock());
            alive.Add(key);
            crystalPhase[key] = CrystalText(rec, "phase");
        }
        // 掉了的：之前记过、这回不在了。
        List<string> gone = new List<string>();
        foreach (string key in crystalLogged.Keys)
            if (key.StartsWith("host:", StringComparison.Ordinal) && !alive.Contains(key)) gone.Add(key);
        for (int i = 0; i < gone.Count; i++)
        {
            crystalLogged.Remove(gone[i]);
            Log("ROSTER-CRYSTAL who=host state=gone seq=" + gone[i].Substring(gone[i].IndexOf(':') + 1)
                + " tc=" + EnemyRosterClock());
        }
        // 自然解除的**原生驱动量**：`GameActorCheeseEffect.IsFinished` 只判
        // `actor.CheeseAmount <= 0f`（`decompiled/GameActorCheeseEffect.cs:84-87`），
        // 而它按 `FreezeDispelFactor`（`GameActor.cs:47` = 20）/秒 衰减（`:121`）。
        // `duration` 对奶酪**完全无效**，所以只能看这个量。
        if (actor != null)
        {
            string cheese = actor.CheeseAmount.ToString("0.00", CultureInfo.InvariantCulture);
            string seenCheese;
            if (!crystalCheeseLogged.TryGetValue(index, out seenCheese) || seenCheese != cheese)
            {
                crystalCheeseLogged[index] = cheese;
                Log("ROSTER-CHEESE idx=" + index + " amount=" + cheese
                    + " cheezen=" + (actor.IsCheezen ? 1 : 0)
                    + " frozen=" + (actor.IsFrozen ? 1 : 0)
                    + " falling=" + (actor.IsFalling ? 1 : 0)
                    + " dt=" + Time.deltaTime.ToString("0.0000", CultureInfo.InvariantCulture)
                    + " hp=" + (actor.healthHaver == null ? "-"
                        : actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture))
                    + " effects=" + EnemyRosterEffectCount(actor)
                    + " tc=" + EnemyRosterClock());
            }
        }
    }

    // `m_activeEffects` 的条数：如果奶酪被重复施加（多发子弹各 ApplyEffect 一次，`Stack` 模式
    // 只减 `elapsed` 不新增，但 `Ignore`/不同 `effectIdentifier` 会新增），衰减速率会翻倍。
    // 记条数是为了解释实测 41/s（r6）与 33/s（r8）都高于 `FreezeDispelFactor` 的 20/s。
    private static int EnemyRosterEffectCount(AIActor actor)
    {
        if (actor == null) return -1;
        FieldInfo field = typeof(GameActor).GetField("m_activeEffects",
            BindingFlags.Instance | BindingFlags.NonPublic);
        IList effects = field == null ? null : field.GetValue(actor) as IList;
        return effects == null ? -1 : effects.Count;
    }

    // 客机侧：产品在 `statusCrystalClient` 里建的每颗晶体（key 是 uint 实例号）。
    private void EnemyRosterCrystalSampleClient()
    {
        IDictionary table = null;
        try { table = Field<IDictionary>("statusCrystalClient"); }
        catch (Exception) { return; }
        if (table == null) return;
        List<string> alive = new List<string>();
        foreach (DictionaryEntry entry in table)
        {
            GameObject instance = CrystalField(entry.Value, "instance") as GameObject;
            // **不能因为 `instance == null` 就跳过**：产品的 `ApplyStatusCrystal` 在 Gone 时
            // `Destroy(crystal.instance); crystal.instance = null;`（`EtgMultiplayerStatusCrystals.cs:257-261`），
            // 跳过的话这条永远不存在于 `alive`，也就永远不会被判成 gone。
            object rec = CrystalField(entry.Value, "record");
            string res = CrystalText(rec, "resource");
            string flags = CrystalText(rec, "flags");
            string key = "client:" + entry.Key;
            string phase = CrystalText(rec, "phase");
            string knownPhase;
            alive.Add(key);
            if (crystalLogged.ContainsKey(key))
            {
                if (crystalPhase.TryGetValue(key, out knownPhase) && knownPhase != phase)
                {
                    crystalPhase[key] = phase;
                    Log("ROSTER-CRYSTAL who=client role=" + role + " id=" + entry.Key
                        + " phase=" + knownPhase + "->" + phase
                        + " instance=" + (instance == null ? 0 : 1)
                        + " at=" + (instance == null ? "-"
                            : instance.transform.position.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                              + instance.transform.position.y.ToString("0.00", CultureInfo.InvariantCulture))
                        + " activeSelf=" + (instance != null && instance.activeSelf ? 1 : 0)
                        + " parent=" + (instance == null || instance.transform.parent == null
                            ? "<none>" : instance.transform.parent.name)
                        + " tc=" + EnemyRosterClock());
                }
                continue;
            }
            crystalLogged[key] = res;
            crystalPhase[key] = phase;
            Vector3 at = instance == null ? Vector3.zero : instance.transform.position;
            Log("ROSTER-CRYSTAL who=client role=" + role + " id=" + entry.Key
                + " res=" + res + " flags=" + flags
                + " at=" + (instance == null ? "-"
                    : at.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                      + at.y.ToString("0.00", CultureInfo.InvariantCulture))
                + " activeSelf=" + (instance != null && instance.activeSelf ? 1 : 0)
                + " parent=" + (instance == null || instance.transform.parent == null
                    ? "<none>" : instance.transform.parent.name)
                + " tc=" + EnemyRosterClock());
        }
        List<string> stale = new List<string>();
        foreach (string key in crystalLogged.Keys)
            if (key.StartsWith("client:", StringComparison.Ordinal) && !alive.Contains(key)) stale.Add(key);
        for (int i = 0; i < stale.Count; i++)
        {
            crystalLogged.Remove(stale[i]);
            Log("ROSTER-CRYSTAL who=client role=" + role + " state=gone id="
                + stale[i].Substring(stale[i].IndexOf(':') + 1) + " tc=" + EnemyRosterClock());
        }
    }

    private readonly Dictionary<string, string> luteLogged = new Dictionary<string, string>();
    // R1 的「画面」：标第一次出现时拍一张（两端各一张），给字段读数配一份独立证据。
    private readonly Dictionary<string, string> luteShot = new Dictionary<string, string>();

    private void EnemyRosterLuteSample(AIActor actor, int index)
    {
        // 和 #446 同一套：持有端读本地那一具，观察端读产品代理。
        // 轮换窗口（`luteclient`）里主机是观察端，本地根本没有 `luteCompanion`。
        bool luteReadLocal = luteClientMode ? role == "B" : role == "A";
        if (luteReadLocal)
        {
            CompanionController companion = luteCompanion;
            bool on = false;
            if (companion != null)
            {
                FieldInfo field = typeof(CompanionController).GetField("m_luteOverheadVfx",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                on = field != null && field.GetValue(companion) as GameObject != null;
            }
            // 「随同伴移动」：标是挂在 Dog 身上的，记一下 Dog 与标的当前位置。
            Vector3 dogAt = Vector3.zero, vfxAt = Vector3.zero;
            bool hasVfx = false;
            if (companion != null)
            {
                dogAt = companion.transform.position;
                FieldInfo vf = typeof(CompanionController).GetField("m_luteOverheadVfx",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                GameObject vfx = vf == null ? null : vf.GetValue(companion) as GameObject;
                if (vfx != null) { hasVfx = true; vfxAt = vfx.transform.position; }
            }
            string state = (on ? "up" : "down")
                + (hasVfx ? " dy=" + (vfxAt.y - dogAt.y).ToString("0.00", CultureInfo.InvariantCulture) : "");
            // 「随同伴移动」：标挂在 Dog 身上，Dog 一动标就跟着动。位置每变一次记一行
            // （按 0.5 格量化，避免每帧刷屏），这样"跟着动"是可读的事实而不是推断。
            if (hasVfx)
            {
                string posKey = "pos:" + Mathf.RoundToInt(dogAt.x * 2f) + "," + Mathf.RoundToInt(dogAt.y * 2f);
                string seenPos;
                if (!luteLogged.TryGetValue(posKey, out seenPos))
                {
                    luteLogged[posKey] = "1";
                    Log("ROSTER-LUTE-MOVE dogAt=" + dogAt.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                        + dogAt.y.ToString("0.00", CultureInfo.InvariantCulture)
                        + " vfxAt=" + vfxAt.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                        + vfxAt.y.ToString("0.00", CultureInfo.InvariantCulture)
                        + " dy=" + (vfxAt.y - dogAt.y).ToString("0.00", CultureInfo.InvariantCulture)
                        + " tc=" + EnemyRosterClock());
                }
            }
            if (on && !luteShot.ContainsKey(role))
            {
                luteShot[role] = "1";
                string file = Path.Combine(Path.Combine(output, "roster-lute"),
                    "vfx-" + role + "-tc" + EnemyRosterClock() + ".png");
                CaptureProbeScreenshot(file);
                Log("ROSTER-LUTE-SHOT role=" + role + " file=" + file + " tc=" + EnemyRosterClock());
            }
            // 标签按**本端角色**打，不写死：轮换窗口里这一端是观察端，写 `host` 会误导。
            string side = (luteClientMode && role != "B") ? "host-observer" : "host";
            string seen;
            if (luteLogged.TryGetValue(side, out seen) && seen == state) return;
            luteLogged[side] = state;
            Log("ROSTER-LUTE-VFX who=" + side + " idx=" + index + " state=" + state
                + " dogAt=" + dogAt.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                + dogAt.y.ToString("0.00", CultureInfo.InvariantCulture)
                + " gun=" + (combatPlayer == null || combatPlayer.CurrentGun == null
                    ? -1 : combatPlayer.CurrentGun.PickupObjectId)
                + " firing=" + (combatPlayer != null && combatPlayer.CurrentGun != null
                    && combatPlayer.CurrentGun.IsFiring ? 1 : 0)
                + " tc=" + EnemyRosterClock());
            return;
        }
        // 客机侧：产品为这具同伴建的标。
        // `companionProxies` 是 `Dictionary<int, Dictionary<uint, CompanionProxy>>`，两层都要展开。
        IDictionary outer = null;
        try { outer = Field<IDictionary>("companionProxies"); }
        catch (Exception) { return; }
        if (outer == null || outer.Count == 0) return;
        // 逐具记录：哪一具（kind + guid/itemId）带了 `luteVfx`。
        // R2 的「orbitals/hover 不误产」要看的是**只有 actor 同伴**带标，
        // 所以不能只回一个 true/false，得把带标的那几具的身份打出来。
        int count = 0;
        int withVfx = 0;
        List<string> tagged = new List<string>();
        foreach (DictionaryEntry slot in outer)
        {
            IDictionary inner = slot.Value as IDictionary;
            if (inner == null) continue;
            count += inner.Count;
            foreach (DictionaryEntry entry in inner)
            {
                if (CrystalText(entry.Value, "luteVfx") == "-") continue;
                withVfx++;
                tagged.Add(CompanionKindTag(CrystalText(entry.Value, "kind"))
                    + ":" + (CrystalText(entry.Value, "guid") != "-"
                        ? CrystalText(entry.Value, "guid") : "item" + CrystalText(entry.Value, "itemId")));
            }
        }
        bool any = withVfx > 0;
        string tagText = tagged.Count == 0 ? "-" : string.Join("+", tagged.ToArray());
        string cstate = any ? "up" : "down";
        if (any && !luteShot.ContainsKey(role))
        {
            luteShot[role] = "1";
            string cshot = Path.Combine(Path.Combine(output, "roster-lute"),
                "vfx-" + role + "-tc" + EnemyRosterClock() + ".png");
            CaptureProbeScreenshot(cshot);
            Log("ROSTER-LUTE-SHOT role=" + role + " file=" + cshot + " tc=" + EnemyRosterClock());
        }
        string cseen;
        if (luteLogged.TryGetValue("client", out cseen) && cseen == cstate) return;
        luteLogged["client"] = cstate;
        // 走代理这一侧既可能是客机、也可能是轮换窗口里的主机，按 role 打标签。
        Log("ROSTER-LUTE-VFX who=observer role=" + role + " state=" + cstate
            + " proxies=" + count + " withVfx=" + withVfx + " tagged=" + tagText
            + " tc=" + EnemyRosterClock());
    }

    // destroy=health|erase（#370 #157）：在 `EnemyRosterKill` 之外换一条**原生**致死路径。
    // 用它的原因：WallMimic 的 `SpawnShardsOnDeath` 是 `DeathAnimTrigger`，它要等死亡剪辑自己播到
    // 带事件名的那一帧才会触发；`HealthHaver.ApplyDamage` 会先把 `HealthHaver.IsDead` 翻成 true，
    // 而 `OnDeathBehavior.AnimationEventTriggered` 的前置判断正是 `healthHaver.IsDead`。换成
    // `AIActor.EraseFromExistence`，它自己在同一次调用里 ApplyDamage 致死之后 `Destroy(gameObject)`，
    // 死亡链仍走原生 `HealthHaver.Die`（`OnPreDeath`/死亡剪辑照常），但这一具不会被降到常驻血线的
    // 形态打不出死亡动画。两条路径都要各自跑一轮，谁也不能替代谁。
    // reveal=1（#370 #157）：把隐藏状态的 WallMimic 走一遍它**自己的**觉醒入口。
    // 为什么需要：这一具的根 `tk2dSpriteAnimator` 在 `WallMimicController.DoIntro` 里被
    // `aiActor.ToggleRenderers(false)` 关掉，而帧号只在 `LateUpdate → UpdateAnimation` 里前进；
    // 关着的 animator 永远停在第 0 帧，于是「死亡剪辑播到带事件名的那一帧」这条原生路径结构性不可达
    //（native-370h 实测：`OnPreDeath` 准时发生、剪辑切到 `die_south`、帧号恒为 0、零碎片）。
    // 夹具只是**靠近**它：`WallMimicController.Update` 拿主玩家的脚点与它自己算出的矩形比对，
    // 命中就 `StartCoroutine(BecomeMimic())`。矩形按朝向外扩，夹具不知道朝向，所以扫一排候选格
    //（它所在格的正下方两排、左右各一格），命中即可；同时用 `HasBeenEngaged` 的原生 setter 兜底
    //（`OnEngaged` 对 `CustomEngageDoer` 调的就是 `StartIntro()`）。夹具不直接调那三个私有方法。
    private IEnumerator EnemyRosterReveal(AIActor actor, PlayerController player, int index)
    {
        if (actor == null || actor.healthHaver == null)
        {
            Log("ROSTER-REVEAL idx=" + index + " skipped=no-actor");
            yield break;
        }
        Log("ROSTER-REVEAL-BEGIN idx=" + index
            + " state=" + (int)actor.State
            + " animEnabled=" + (actor.spriteAnimator != null && actor.spriteAnimator.enabled ? 1 : 0)
            + " hp=" + actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
            + " playerAt=" + EnemyRosterVec(player.CenterPosition)
            + " actorAt=" + EnemyRosterVec(actor.CenterPosition)
            + " cell=" + actor.GridPosition + " tc=" + EnemyRosterClock());
        Vector2 home = player.CenterPosition;
        IntVector2 cell = actor.GridPosition;
        bool formed = false;
        string hit = "-";
        // 候选点：先站到它自己的中心（矩形是围着碰撞盒外扩出来的，中心必然在内），
        // 再按距离由近到远扫它周围三格内的地板格（不知道朝向，上下左右都试）。
        List<Vector2> probes = new List<Vector2>();
        probes.Add(actor.CenterPosition);
        for (int ring = 1; ring <= 3; ring++)
            for (int dx = -ring; dx <= ring; dx++)
                for (int dy = -ring; dy <= ring; dy++)
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) == ring)
                        probes.Add((cell + new IntVector2(dx, dy)).ToCenterVector2());
        // 原生入口兜底：`HasBeenEngaged` 的 setter 在 `OnEngaged` 里对 `CustomEngageDoer`
        // 调 `StartIntro()`。它在生成时已经跑过一次 `DoIntro`，所以这里只做幂等的一次尝试。
        try { if (!actor.HasBeenEngaged) actor.HasBeenEngaged = true; }
        catch (Exception) { }
        for (int p = 0; p < probes.Count && !formed; p++)
        {
            EnemyRosterWarp(player, probes[p]);
            float until = Time.realtimeSinceStartup + 0.25f;
            while (Time.realtimeSinceStartup < until)
            {
                EnemyRosterKeepPlayersAlive();
                if (actor != null && actor.spriteAnimator != null && actor.spriteAnimator.enabled)
                {
                    formed = true;
                    hit = EnemyRosterVec(probes[p]);
                    break;
                }
                yield return null;
            }
        }
        if (!formed)
        {
            // 矩形与 setter 都不成立时，至少把它自己的状态留证，供下一轮判断是哪一条不通。
            EnemyRosterWarp(player, home);
            Log("ROSTER-REVEAL-TIMEOUT idx=" + index + " state=" + (int)actor.State
                + " animEnabled=" + (actor.spriteAnimator != null && actor.spriteAnimator.enabled ? 1 : 0)
                + " hidden=" + EnemyRosterHiddenFlag(actor)
                + " tc=" + EnemyRosterClock());
            yield break;
        }
        Log("ROSTER-REVEAL-FORM idx=" + index + " cellOffset=" + hit + " state=" + (int)actor.State
            + " animEnabled=1 clip=" + (actor.spriteAnimator.CurrentClip != null
                ? actor.spriteAnimator.CurrentClip.name : "-")
            + " frame=" + (actor.spriteAnimator.CurrentClip != null ? actor.spriteAnimator.CurrentFrame : -1)
            + " hp=" + actor.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
            + " tc=" + EnemyRosterClock());
        EnemyRosterWarp(player, home);
        Log("ROSTER-REVEAL-END idx=" + index + " finished=1 tc=" + EnemyRosterClock());
    }

    // 只读：WallMimicController 的 `m_isHidden`（私有）。读不到就回 "?"，不猜。
    private static string EnemyRosterHiddenFlag(AIActor actor)
    {
        try
        {
            Component controller = null;
            Component[] all = actor.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                if (all[i].GetType().Name == "WallMimicController") { controller = all[i]; break; }
            }
            if (controller == null) return "none";
            FieldInfo hidden = AccessTools.Field(controller.GetType(), "m_isHidden");
            if (hidden == null) return "?";
            return hidden.GetValue(controller).ToString();
        }
        catch (Exception) { return "!"; }
    }

    private static bool EnemyRosterDestroy(AIActor actor, string mode, Vector2 direction)
    {
        if (actor == null || actor.healthHaver == null) return false;
        if (string.Equals(mode, "erase", StringComparison.OrdinalIgnoreCase))
        {
            try { actor.EraseFromExistence(false); }
            catch (Exception) { }
        }
        else
        {
            try { actor.healthHaver.ApplyDamage(1000000f, direction, "etgm-roster-destroy",
                CoreDamageTypes.None, DamageCategory.Unstoppable, true); }
            catch (Exception) { }
        }
        return !actor || actor.healthHaver == null || actor.healthHaver.IsDead;
    }

    // #370 无剪辑终局的主机侧绑定：在 `EnemyRosterKill`/`EnemyRosterDestroy` **之前**只读查产品的
    // `enemyStates`，把这一具在线上用的 wire id 记下来。客机只能用同一个 id 找自己那具副本 ——
    // GUID 会重复（同 GUID 的既有怪、分体、召唤物），按 GUID 猜就会把两次死亡绑错。
    // 找不到就是 -1（显式写出，不猜）。
    private void EnemyRosterDeathOwner(AIActor actor, int index, string guid, string method)
    {
        int wireId = -1;
        try
        {
            IDictionary states = Field<IDictionary>("enemyStates");
            if (states != null)
            {
                foreach (DictionaryEntry entry in states)
                {
                    AIActor candidate = null;
                    try { candidate = Member<AIActor>(entry.Value, "actor"); }
                    catch (Exception) { candidate = null; }
                    if (candidate == null || !ReferenceEquals(candidate, actor)) continue;
                    // `EnemyState.wireId` 只在终态时才补写；键本身就是这一具的线上 id。
                    // 先取产品自己写的 wireId（> 0 才是真的分配过），否则退回表键。
                    int stored = -1;
                    try { stored = Member<ushort>(entry.Value, "wireId"); }
                    catch (Exception) { stored = -1; }
                    int key = unchecked((ushort)(int)entry.Key);
                    wireId = stored > 0 ? stored : key;
                    break;
                }
            }
        }
        catch (Exception) { wireId = -1; }
        Log("ROSTER-DEATH-OWNER idx=" + index + " guid=" + guid + " role=" + role
            + " wireId=" + wireId + " instance=" + (actor != null ? actor.GetInstanceID() : -1)
            + " method=" + method + " tc=" + EnemyRosterClock());
    }

    private static bool EnemyRosterKill(AIActor actor, string source, Vector2 direction)
    {
        if (actor == null || actor.healthHaver == null) return false;
        HealthHaver health = actor.healthHaver;
        if (health.IsDead) return true;
        try
        {
            health.IsVulnerable = true;
            health.PreventAllDamage = false;
            health.ApplyDamage(1000000f, direction, source, CoreDamageTypes.None, DamageCategory.Unstoppable, true);
        }
        catch (Exception) { }
        return health.IsDead;
    }

    // Removes enemies that were not present when the roster began (the entry itself, split children,
    // summons). First pass uses the native lethal damage path; the second pass erases whatever is
    // still there (invulnerable bodies, intro states) through the native EraseFromExistence.
    private int EnemyRosterClearLeftovers(HashSet<int> baseline, bool erase)
    {
        List<AIActor> extra = new List<AIActor>();
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
            if (actor != null && !baseline.Contains(actor.GetInstanceID())
                && actor.healthHaver != null && !actor.healthHaver.IsDead)
                extra.Add(actor);
        for (int i = 0; i < extra.Count; i++)
        {
            try
            {
                if (erase) extra[i].EraseFromExistence(true);
                else EnemyRosterKill(extra[i], "etgm-roster-clear", Vector2.up);
            }
            catch (Exception) { }
        }
        return extra.Count;
    }

    private static void EnemyRosterKeepPlayersAlive()
    {
        GameManager manager = GameManager.Instance;
        if (manager == null || manager.AllPlayers == null) return;
        for (int i = 0; i < manager.AllPlayers.Length; i++)
        {
            PlayerController candidate = manager.AllPlayers[i];
            if (candidate == null || candidate.healthHaver == null || candidate.healthHaver.IsDead) continue;
            float maximum = candidate.healthHaver.GetMaxHealth();
            if (candidate.healthHaver.GetCurrentHealth() < maximum * 0.5f)
                candidate.healthHaver.ForceSetCurrentHealth(maximum);
        }
    }
}







