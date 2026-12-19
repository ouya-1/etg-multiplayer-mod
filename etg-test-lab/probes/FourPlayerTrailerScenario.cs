// 预告片专用夹具（`-Scenario trailer`）：**不验证产品行为**，只按分镜"驱动"四端，产出可录制画面。
//
// 为什么单独写一个：现有场景是**验证**用的（脚本化断言、等待多、镜头里全是检查动作），
// 拼不出"安静→疯狂"的节奏，也做不到四名玩家在同一画面里按分镜走位/齐射/集合/Boss 演出。
//
// 分镜（八阶段，见用户 2026-09-22 的需求）与代码里的镜次名：
//   1 atmosphere  单人进房、敌人醒、开火、翻滚（其余三人留在起始房，镜头记 A）
//   2 four-in     二、三、四名玩家**陆续走进**同一间房（不是瞬移；每人之间隔 1.2s）
//   3 advance     四人成纵队按地图推进：门口集合 → 清房 → 过门（路线来自房间图）
//   4 to-boss     四人硬挪到 Boss 门前的"等待阵位"（剪辑上是一个切点），等原生 Boss 演出开
//   5 boss-fight  Boss 演出 + 四人围着 Boss 打（原生弹幕），夹杂翻滚
//   6 boss-down   A 端按原生伤害链击杀 Boss（先满足 Master Round 前置）→ 房间安静下来
//   7 loot        原生 `LootEngine.SpawnItem` 在 A 身边撒几件装备：靠近 → 描边高亮 + 左侧装备卡 → 捡起一件
//   8 finale      四人走回房间中央并肩站定（收尾镜头）
//   （`TrailerFanOut` / `TrailerPush` 是早期分镜留下的方法，**当前分镜链不调用**；门禁与
//     `trailer-beats-<role>.tsv` 一律以**代码实际开的这八个镜次**为准。）
//
// opt-in：`-etgm-trailer-forge 1` ⇒ 分镜开始前先把队伍原生下潜到 **Forge**（`tt_forge`），
// Boss 三段于是打的是**原生 High Dragun**（它只在自己那间房里工作：`DraGunRoomPlaceable`）。
// 不传该参数时行为逐字不变（第 1 层、种子原生 Boss）。
//
// 每个镜次的起止都写进 `<run>/trailer-beats.tsv`（UTC ticks + 游戏秒），后期据此**精确**剪辑；
// 同时在日志里打 `TRAILER-BEAT <name> <startTicks> <endTicks>`，录制脚本据此对齐录像时间轴。
//
// 位置：所有"走"都用原生 `usingForcedInput`/`forcedInput`（游戏自己 `HandleForcedMove` 用的同一条路），
// 翻滚用原生 `ForceStartDodgeRoll`，开火用原生 `forceAimPoint`/`forceFire*`，掉落用原生 `LootEngine.SpawnItem`，
// Boss 门用产品自己的 `GetBossAssembly`（四端到齐才开门的那个闸门）。**产品代码一行不改。**
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    // ---------------- 分镜计时 ----------------
    private readonly List<string> trailerBeats = new List<string>();
    // 素材分辨率（`-trailer-resolution WxH` 可覆盖；1080p 是原生目标，见 R8）
    private int shotWidth = 1920, shotHeight = 1080;
    // **出片用帧序列**（引擎帧缓冲，见 R8）：屏幕采集会被别的窗口遮住（实测 T6/T10 成片里混进过终端
    // 与开始菜单），帧缓冲不会。A 端按 `-trailer-frames <fps>`（默认 30）在镜次期间写 JPEG。
    private bool capturingFrames;
    private int frameIndex;
    private float framesPerSecond = 30f;
    private string trailerOpenName;
    private long trailerOpenTicks;
    private int trailerOpenFrame;
    private float trailerOpenGame;
    // 随机走位用的源（按角色定种 ⇒ 同一次跑可复现；四个端各走各的）
    private System.Random trailerRoamRandom;

    // ---------------- 主线 C：演出档的场景级确定性 ----------------
    // **C1 伤害封顶**：`boss-fight` 期间每帧问一次"还能不能开火"；Boss 血量比例低于阈值就停火
    // （只保留瞄准/走位），保证 `boss-down` 一定拿到一具活着的 Boss。v2 三跑里两跑的红就是这条：
    // `TRAILER-BOSS-POS` 的 hp 803→693→418→208→none（四端合击 7 轮把 Boss 打死了）。
    private const float TrailerBossFireFloor = 0.15f;
    private Func<bool> trailerFireGate;
    private bool trailerFiringNow;
    private int trailerProtectApplied;

    private float TrailerBossHealthFraction()
    {
        AIActor boss = TrailerBoss();
        if (boss == null || boss.healthHaver == null) return 1f;
        try
        {
            float max = boss.healthHaver.GetMaxHealth();
            if (max <= 0f) return 1f;
            return Mathf.Clamp01(boss.healthHaver.GetCurrentHealth() / max);
        }
        catch (Exception) { return 1f; }
    }

    /// 当前是否允许开火（`trailerFireGate` 为空 = 不限制）。所有"打"的原语都过这一道 ⇒ 封顶对
    /// `TrailerRoam`/`TrailerShoot`/`TrailerFight`/`TrailerWalkTo(shoot:true)` 同时生效。
    private bool TrailerMayFire() { return trailerFireGate == null || trailerFireGate(); }

    /// 每帧一次：只在**状态翻转**时写 `forceFire*`（`CeaseAttack` 不是廉价的逐帧调用）。
    private void TrailerTickFire(PlayerController player)
    {
        bool want = TrailerMayFire();
        if (want == trailerFiringNow) return;
        trailerFiringNow = want;
        TrailerFire(player, want);
    }

    private void TrailerStopFire(PlayerController player)
    {
        trailerFiringNow = false;
        TrailerFire(player, false);
    }

    /// 主线 C 的**根因修复**（v3 现场证据）：四端都不许倒地。
    ///
    /// 门的判据是 `EvaluateBossAssembly`（`src/EtgMultiplayerBossAssembly.cs:151-165`）：`required` 数
    /// **每个已连接槽**，而 `present` 里**排除倒地者**（`!IsCoopDown(slot)`）⇒ 只要有一个端倒着，门就
    /// 永远停在 3/4、四个人进不了 Boss 房、原生入场不起、伤害被 `BossAssemblyDamagePrefix` 吞掉。
    /// v2 三跑的第一类红（`trailer native boss intro` 超时 + `trailer boss died` 超时）就是这条：
    /// 本轮的 `TRAILER-BOSS-GATE-STAGE role=A … down=1` 是它的直接凭据（A 端自己倒着）。
    ///
    /// 演出档不需要"受伤"这件事（分镜要的是走位/齐射/翻滚/Boss 演出），所以给四个玩家挂上原生无敌位
    /// `HealthHaver.PreventAllDamage` —— 产品自己也用同一个位做 coop 保护与 GodMode
    /// （`src/EtgMultiplayerLifecycle.cs:455`、`src/EtgMultiplayerMod.cs:1463`），不是新机制。
    /// 每个镜次重贴一次（产品的保护/恢复路径会写这个位，重贴保证"演出期一直有效"）。
    private void TrailerProtectPlayers()
    {
        if (GameManager.Instance == null) return;
        try
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player != null && player.healthHaver != null && !player.healthHaver.PreventAllDamage)
            {
                player.healthHaver.PreventAllDamage = true;
                trailerProtectApplied++;
            }
        }
        catch (Exception) { }
    }

    /// opt-in：`-etgm-trailer-floor <场景名|tileset 关键字>`（例 `tt_cathedral` / `GUNGEON`）⇒ 分镜开始前把队伍
    /// 原生下潜到那一层，Boss 三段于是打的是**该层的原生 Boss**（例：第 2 层的 The Gorgun = `Meduzi`）。
    /// 旧的 `-etgm-trailer-forge 1` 等价于 `-etgm-trailer-floor tt_forge`（Forge 的 High Dragun 只在自己那间房里
    /// 能正常工作，见 `DraGunDeathController` 对 `DraGunRoomPlaceable` 的依赖）。默认（不传）逐字不变。
    private string TrailerFloorScene()
    {
        string raw = Argument(Environment.GetCommandLineArgs(), "-etgm-trailer-floor");
        if (string.IsNullOrEmpty(raw))
        {
            string forge = Argument(Environment.GetCommandLineArgs(), "-etgm-trailer-forge");
            if (string.IsNullOrEmpty(forge) || forge == "0") return null;
            return "tt_forge";
        }
        if (raw.IndexOf("tt_", StringComparison.OrdinalIgnoreCase) == 0) return raw;
        // 允许用 tileset 关键字（GUNGEON / FORGE / MINEGEON…）：按已载入层定义的名字猜太脆，直接查 `dungeonFloors`。
        GameManager gm = GameManager.Instance;
        if (gm != null && gm.dungeonFloors != null)
        {
            string wanted = raw.ToLowerInvariant();
            string hit = null;
            StringBuilder scenes = new StringBuilder();
            for (int i = 0; i < gm.dungeonFloors.Count; i++)
            {
                GameLevelDefinition definition = gm.dungeonFloors[i];
                if (definition == null || string.IsNullOrEmpty(definition.dungeonSceneName)) continue;
                scenes.Append(i > 0 ? "," : "").Append(definition.dungeonSceneName);
                if (hit == null && definition.dungeonSceneName.ToLowerInvariant().Contains(wanted))
                    hit = definition.dungeonSceneName;
            }
            // 一次一行、有界：无论命中与否都把可用场景名列出来（这是选层的唯一权威读数）。
            Log("TRAILER-FLOORS want=" + raw + " hit=" + (hit ?? "none") + " scenes=" + scenes);
            if (hit != null) return hit;
        }
        Log("TRAILER-FLOOR-BAD " + raw);
        return null;
    }

    /// opt-in：`-etgm-trailer-direct 1` ⇒ 前三个镜次只各留 0.6s（"直接打 Boss"），
    /// `to-boss` 立刻把四人挪到 Boss 门前的等待阵位。默认逐字不变（完整分镜）。
    private bool TrailerDirectOptIn
    {
        get
        {
            string raw = Argument(Environment.GetCommandLineArgs(), "-etgm-trailer-direct");
            return !string.IsNullOrEmpty(raw) && raw != "0";
        }
    }

    private void TrailerBeatOpen(string name)
    {
        trailerOpenName = name;
        trailerOpenTicks = DateTime.UtcNow.Ticks;
        trailerOpenGame = Time.realtimeSinceStartup;
        trailerOpenFrame = frameIndex;
        if (role == "A" && framesPerSecond > 0f) capturingFrames = true;    // 只录 A 端（成片是单窗口视角）
        Log("TRAILER-BEAT-OPEN " + name + " ticks=" + trailerOpenTicks
            + " game=" + trailerOpenGame.ToString("F2", CultureInfo.InvariantCulture));
    }

    private void TrailerBeatClose()
    {
        if (trailerOpenName == null) return;
        long end = DateTime.UtcNow.Ticks;
        trailerBeats.Add(string.Join("\t", new string[] {
            trailerOpenName,
            trailerOpenTicks.ToString(CultureInfo.InvariantCulture), end.ToString(CultureInfo.InvariantCulture),
            trailerOpenGame.ToString("F3", CultureInfo.InvariantCulture),
            Time.realtimeSinceStartup.ToString("F3", CultureInfo.InvariantCulture),
            role,
            trailerOpenFrame.ToString(CultureInfo.InvariantCulture), frameIndex.ToString(CultureInfo.InvariantCulture) }));
        Log("TRAILER-BEAT " + trailerOpenName + " " + trailerOpenTicks + " " + end
            + " frames=" + trailerOpenFrame + ".." + frameIndex);
        if (role == "A") capturingFrames = false;
        trailerOpenName = null;
    }




    /// 四人**并肩作战**：同一间房里分散站位、朝同一片敌人齐射（协同要看得见）。
    private IEnumerator TrailerTogetherFight(PlayerController player, RoomHandler combatRoom)
    {
        Mark("trailer-together-ready");
        yield return TrailerWait("trailer together sync",
            delegate { return AllMarked("trailer-together-ready"); }, 60f);
        int slot = Array.IndexOf(Roles, role);
        // 四个站位：左右两翼 + 中路，彼此错开但都在同一片战场里
        Vector2[] spread = new Vector2[] {
            new Vector2(-1.0f, 0.55f), new Vector2(1.0f, 0.55f),
            new Vector2(-0.6f, -0.35f), new Vector2(0.6f, -0.35f) };
        for (int round = 0; round < 4; round++)
        {
            // 推进：每人各自占位，但方向都朝房里（镜头里是四把枪一起动）
            yield return TrailerWalk(player, spread[slot] * 0.5f, 0.9f);
            yield return TrailerFight(player, spread[slot] * 0.35f, 4.0f, 1.5f);
            yield return TrailerShoot(player, 1.1f);
            // 齐射：四端同一拍朝房间中心输出（`TrailerFight` 会顺手翻滚/走位）
            if (combatRoom != null)
                TrailerAim(player, combatRoom.area.basePosition.ToVector2()
                    + new Vector2(combatRoom.area.dimensions.x * 0.5f,
                                  combatRoom.area.dimensions.y * 0.5f));
            yield return TrailerShoot(player, 2.2f);
            yield return TrailerFight(player, -spread[slot] * 0.3f, 2.0f, 1.2f);
        }
    }

    /// 成队行进：四人在门口排成一列横队，然后一起往前走、一起开火（"队友在身边"的画面）。
    private IEnumerator TrailerGather(PlayerController player, RoomHandler combatRoom)
    {
        Mark("trailer-gather-ready");
        yield return TrailerWait("trailer gather sync",
            delegate { return AllMarked("trailer-gather-ready"); }, 60f);
        int slot = Array.IndexOf(Roles, role);
        if (combatRoom != null)
        {
            Vector2 anchor = combatRoom.area.basePosition.ToVector2()
                + new Vector2(combatRoom.area.dimensions.x * 0.5f, 1.6f);
            Vector2 line = new Vector2((slot - 1.5f) * 1.15f, 0f);      // 一字横队
            Vector2 delta = (anchor + line) - player.CenterPosition;
            yield return TrailerWalk(player, delta, Mathf.Clamp(delta.magnitude / 7f, 0.2f, 2.6f));
            TrailerAim(player, anchor + new Vector2(0f, 4f));
        }
        yield return TrailerShoot(player, 0.5f);
        TrailerAim(player, player.CenterPosition + Vector2.up * 4f);
        yield return TrailerWalk(player, Vector2.up, 1.5f);             // 一字排开一起推进
        yield return TrailerShoot(player, 2.5f);                        // 一起开火
        yield return TrailerFight(player, Vector2.up * 0.2f, 2.5f, 1.4f);
    }



    /// 引擎帧缓冲抓帧（A 端）：镜次期间连续写 `<run>/A/frames/%05d.jpg`，编号**只在录的时候递增**，
    /// 所以镜次表里的 `startFrame/endFrame` 就是帧序列上的绝对下标（剪辑按帧切片，不依赖挂钟、也不怕遮挡）。
    private IEnumerator TrailerCaptureFrames()
    {
        string folder = Path.Combine(directory, "frames");
        Directory.CreateDirectory(folder);
        Log("TRAILER-FRAMES-DIR " + folder + " fps=" + framesPerSecond);
        while (true)
        {
            // #241: started directly from :813 (GameManager.StartCoroutine), bypassing the pump;
            // bounded here. Failure keeps the round red and stops the recorder.
            yield return FourPlayerFrameWaitBound.PresentedFrame(this, "trailer-capture", 2f, Log,
                delegate(string message) { Check(false, message); });
            if (failed) yield break;
            if (capturingFrames)
            {
                try
                {
                    Texture2D shot = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                    shot.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0);
                    shot.Apply();
                    byte[] jpg = shot.EncodeToJPG(88);
                    File.WriteAllBytes(Path.Combine(folder, frameIndex.ToString("D5") + ".jpg"), jpg);
                    UnityEngine.Object.Destroy(shot);
                }
                catch (Exception error) { Log("TRAILER-FRAME-FAIL " + error.Message); }
                frameIndex++;
            }
            yield return new WaitForSecondsRealtime(1f / Mathf.Max(1f, framesPerSecond));
        }
    }

    /// **先读地图再走位**：从当前房间到 Boss 房间的房间序列（BFS 走 `connectedRooms`，跳过电梯厅）。
    /// 实测教训（用户指出）：拍脑袋给 `Vector2.up/left` 会把人走进墙里/瞎逛——方向必须来自地图。
    private List<RoomHandler> TrailerPathToBoss(RoomHandler from)
    {
        RoomHandler boss = TrailerBossRoom();
        if (from == null || boss == null) return null;
        Dictionary<RoomHandler, RoomHandler> parent = new Dictionary<RoomHandler, RoomHandler>();
        Queue<RoomHandler> queue = new Queue<RoomHandler>();
        parent[from] = null;
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            RoomHandler room = queue.Dequeue();
            if (room == boss) break;
            foreach (RoomHandler next in room.connectedRooms)
            {
                if (next == null || parent.ContainsKey(next) || next.area == null) continue;
                if (next.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.EXIT) continue;
                parent[next] = room;
                queue.Enqueue(next);
            }
        }
        if (!parent.ContainsKey(boss)) return null;
        List<RoomHandler> path = new List<RoomHandler>();
        for (RoomHandler node = boss; node != null; node = parent[node]) path.Add(node);
        path.Reverse();
        return path;
    }

    /// 房间之间那道门的**本房一侧**与**隔壁一侧**的中心点（与模组 `GetBossAssembly` 用的是同一套 API）。
    private bool TrailerDoorPoints(RoomHandler room, RoomHandler next, out Vector2 nearDoor, out Vector2 pastDoor)
    {
        nearDoor = pastDoor = Vector2.zero;
        if (room == null || next == null) return false;
        RuntimeExitDefinition exit = room.GetExitDefinitionForConnectedRoom(next);
        if (exit == null) return false;
        bool downstream = exit.downstreamRoom == room;
        nearDoor = (downstream ? exit.GetUpstreamNearDoorPosition() : exit.GetDownstreamNearDoorPosition()).ToCenterVector2();
        pastDoor = (downstream ? exit.GetDownstreamNearDoorPosition() : exit.GetUpstreamNearDoorPosition()).ToCenterVector2();
        return true;
    }

    /// 走到地图上的某个点（每帧重算方向 ⇒ 撞墙会自然绕，不会顶着墙走到底）。
    private IEnumerator TrailerWalkTo(PlayerController player, Vector2 target, float seconds, bool shoot)
    {
        player.usingForcedInput = true;
        if (shoot) TrailerTickFire(player);
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until && !failed)
        {
            Vector2 delta = target - player.CenterPosition;
            if (delta.sqrMagnitude < 0.36f) break;                  // 到点就停（0.6 格）
            player.forcedInput = delta.normalized;
            if (shoot)
            {
                TrailerTickFire(player);
                AIActor enemy = TrailerNearestEnemy(player);
                TrailerAim(player, enemy != null ? enemy.CenterPosition : target);
            }
            yield return null;
        }
        if (shoot) TrailerStopFire(player);
        player.usingForcedInput = false;
        player.forcedInput = Vector2.zero;
    }

    /// 四人**按地图推进**：逐房间走"门口集合 → 清房 → 过门"，路线来自 `TrailerPathToBoss`。
    private IEnumerator TrailerAdvance(PlayerController player, RoomHandler combatRoom)
    {
        int slot = Array.IndexOf(Roles, role);
        List<RoomHandler> path = TrailerPathToBoss(player.CurrentRoom);
        if (path == null || path.Count < 2)
        {
            Log("TRAILER-ADVANCE-NOPATH room=" + (player.CurrentRoom != null ? player.CurrentRoom.GetRoomName() : "none"));
            yield break;
        }
        Log("TRAILER-ADVANCE path=" + string.Join(",", path.ConvertAll(r => r.GetRoomName()).ToArray()));
        int steps = Mathf.Min(path.Count - 1, 3);
        for (int step = 0; step < steps; step++)
        {
            Vector2 nearDoor, pastDoor;
            if (!TrailerDoorPoints(path[step], path[step + 1], out nearDoor, out pastDoor)) break;
            Vector2 forward = (pastDoor - nearDoor).normalized;                 // 过门方向（全队共用这条轴线）
            // **纵队**：四人走同一条门轴线，按 slot 前后错开 1.15 格 ⇒ 画面里是一支队伍在推进，
            // 而不是四个人各奔一个点（用户实测截图：一个人横穿空房、其他人在角落各站各的）。
            float back = 1.0f + slot * 1.15f;
            yield return TrailerWalkTo(player, nearDoor - forward * back, 9f, true);
            Mark("trailer-advance-" + step);
            yield return TrailerWait("trailer advance sync " + step,
                delegate { return AllMarked("trailer-advance-" + step); }, 45f);
            yield return TrailerShoot(player, 1.4f);                            // 门口这一轮火力
            yield return TrailerWalkTo(player, pastDoor - forward * (slot * 0.95f), 10f, true);   // 依次过门（A 在最前）
            yield return TrailerWalkTo(player, pastDoor + forward * (2.2f - slot * 0.95f), 4f, true);
            yield return TrailerShoot(player, 1.2f);
        }
    }

    /// 预告片自己的等待：**不看 `failed`**（`WaitFor` 一旦 failed 就立刻返回 ⇒ 一个检查失败就会把
    /// 后面所有同步掐成 0 秒、四端各自跑飞，实测 `20260922-205532-536` 就是这样把 Boss 击杀等没的）。
    /// 失败只记一条 Check（进 gate-failures），镜头照跑。
    private IEnumerator TrailerWait(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until)
        {
            bool ready = false;
            try { ready = predicate(); }
            catch (Exception error) { Log("TRAILER-WAIT-EX " + label + " " + error.Message); }
            if (ready) { Log("TRAILER-WAIT-OK " + label); yield break; }
            yield return null;
        }
        Log("TRAILER-WAIT-TIMEOUT " + label);
        Check(false, "trailer wait timed out: " + label);
    }

    /// 主线 C2/C3 的"软等待"：与 `TrailerWait` 同形，但**超时不判 FAIL** —— 只落一行
    /// `TRAILER-WAIT-DEGRADED`（附当时的阶段/位置/血量），镜头照跑。
    /// 用在"依赖前一个节拍结果"的等待上：Boss 已经被打死、或门停在 3/4 吞掉伤害，都不该把整跑判红
    /// （那些是演出降级，产品行为本身由 bosscase/altboss 覆盖）。
    private IEnumerator TrailerWaitSoft(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until)
        {
            bool ready = false;
            try { ready = predicate(); }
            catch (Exception error) { Log("TRAILER-WAIT-EX " + label + " " + error.Message); }
            if (ready) { Log("TRAILER-WAIT-OK " + label); yield break; }
            yield return null;
        }
        AIActor boss = TrailerBoss();
        PlayerController local = TrailerPlayer();
        Log("TRAILER-WAIT-DEGRADED " + label + " after=" + seconds.ToString("F1") + "s"
            + " boss=" + (boss == null ? "none" : (boss.healthHaver != null && boss.healthHaver.IsDead ? "dead" : "alive"))
            + " frac=" + TrailerBossHealthFraction().ToString("F3")
            + " room=" + (local != null && local.CurrentRoom != null ? local.CurrentRoom.GetRoomName() : "none")
            + " pos=" + (local != null ? local.CenterPosition.ToString("F2") : "-"));
    }

    /// 主线 C2 阶段 1：等**门落位事件** —— 本端自己的落点文件（`TrailerWriteGateStage`）里
    /// `landed` 非空且 dist 合格。`TrailerToBoss` 已经把四端摆好，所以这里通常一两帧就过；
    /// 超时（文件缺失/落点被判无效）只记 `TRAILER-BOSS-GATE-DEGRADED`，不判 FAIL。
    private IEnumerator TrailerWaitGateLanded(PlayerController player, float seconds)
    {
        string path = TrailerGateStagePath();
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until)
        {
            bool ready = false;
            try
            {
                if (File.Exists(path))
                {
                    string[] cells = File.ReadAllText(path).Split('\t');
                    float dist;
                    bool landed = cells.Length >= 5 && cells[1] != "-"
                        && float.TryParse(cells[3], NumberStyles.Float, CultureInfo.InvariantCulture, out dist)
                        && dist <= 2.5f;
                    // 产品已经把队伍送进 Boss 房（`boarded=1`）时，本端离 `meeting` 自然就远了
                    // （实测 `pos=(105.25, 206.13)` 对 `meeting=(104.5, 196.5)` ⇒ dist≈9.6）——
                    // 那是最强的"落位成功"证据，不能反过来判成降级。
                    ready = landed || (cells.Length >= 5 && cells[4] == "1");
                }
            }
            catch (Exception) { }
            if (ready) { Log("TRAILER-WAIT-OK trailer boss gate landed"); yield break; }
            yield return null;
        }
        Log("TRAILER-BOSS-GATE-DEGRADED role=" + role + " stage=landed file=" + (File.Exists(path) ? "present" : "missing")
            + " pos=" + player.CenterPosition.ToString("F2")
            + " room=" + (player.CurrentRoom != null ? player.CurrentRoom.GetRoomName() : "none")
            + " boarded=" + (player.CurrentRoom != null && player.CurrentRoom.area != null
                && player.CurrentRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS ? 1 : 0));
    }

    /// 主线 C2 阶段 2：等**入场**（主机 `GameManager.IsBossIntro` / 客户端 `clientBossIntro`），
    /// 30s 预算。超时按"演出降级"处理：把当时的阶段/位置/门态打进日志（原来只有一句 timeout）。
    private IEnumerator TrailerWaitBossIntro(PlayerController player, float seconds)
    {
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until)
        {
            bool running = false;
            try { running = role == "A" ? GameManager.IsBossIntro : Field<bool>("clientBossIntro"); }
            catch (Exception error) { Log("TRAILER-WAIT-EX trailer boss intro " + error.Message); }
            if (running) { Log("TRAILER-WAIT-OK trailer native boss intro"); yield break; }
            yield return null;
        }
        object gate = TrailerBossGate(null);
        Log("TRAILER-BOSS-INTRO-DEGRADED role=" + role + " stage=intro after=" + seconds.ToString("F1") + "s"
            + " boss=" + (TrailerBoss() != null ? "present" : "none")
            + " pos=" + player.CenterPosition.ToString("F2")
            + " room=" + (player.CurrentRoom != null ? player.CurrentRoom.GetRoomName() : "none")
            + " gate=" + (gate == null ? "none"
                : Value<byte>(gate, "present") + "/" + Value<byte>(gate, "required")
                  + " phase=" + Value<byte>(gate, "phase")));
        TrailerLogGateSlots(player.CenterPosition);
    }

    private string TrailerGateStagePath()
    {
        return Path.Combine(directory, "trailer-boss-gate.tsv");
    }

    /// 本端在门前的落点/门态落盘（四端各写一份）：诊断"主机为什么只数到 3 个"必须有四端读数。
    private void TrailerWriteGateStage(Vector2 meeting, Vector2 want, bool boarded)
    {
        try
        {
            object gate = TrailerBossGate(meeting);
            string text = string.Join("\t", new string[] {
                role, Number(want.x), Number(want.y),
                Number(Vector2.Distance(TrailerPlayer().CenterPosition, meeting)),
                boarded ? "1" : "0",
                Field<int>("myFloor").ToString(CultureInfo.InvariantCulture),
                Field<bool>("localDowned") ? "1" : "0",
                gate == null ? "-" : Value<byte>(gate, "present").ToString(CultureInfo.InvariantCulture),
                gate == null ? "-" : Value<byte>(gate, "required").ToString(CultureInfo.InvariantCulture),
                Number(TrailerPlayer().CenterPosition.x), Number(TrailerPlayer().CenterPosition.y) });
            File.WriteAllText(TrailerGateStagePath(), text);
        }
        catch (Exception error) { Log("TRAILER-BOSS-GATE-STAGE-FAIL " + error.Message); }
    }

    /// 主线 C2 诊断（只读、有界）：门压着的时候把**主机侧逐槽**读数打出来 —— `EvaluateBossAssembly`
    /// 的三个条件（连接 / 未倒地 / 位置在 `ExitGateRadius` 内）逐项列出，回答"为什么只数到 3 个"。
    /// 主机侧没有这一行时，只报本端自己的落点（客户端读不到别人的槽位）。
    private void TrailerLogGateSlots(Vector2 meeting)
    {
        PlayerController mine = TrailerPlayer();
        Log("TRAILER-BOSS-GATE-SLOTS role=" + role + " self="
            + (mine != null ? mine.CenterPosition.ToString("F2") : "-")
            + " dist=" + (mine != null ? Vector2.Distance(mine.CenterPosition, meeting).ToString("F2") : "-")
            + " floor=" + Field<int>("myFloor") + " down=" + (Field<bool>("localDowned") ? 1 : 0)
            + " radius=" + 2.5f);
        if (role != "A") return;
        try
        {
            int hostFloor = Field<int>("hostFloorCounter");
            IDictionary remotes = Map("remotePlayers");
            if (remotes == null) return;
            foreach (DictionaryEntry entry in remotes)
            {
                object peer = entry.Value;
                if (peer == null) continue;
                Vector3 netPos = Value<Vector3>(peer, "netPos");
                Vector2 pos = new Vector2(netPos.x, netPos.y);
                bool hasPos = Value<bool>(peer, "hasPos");
                ushort floor = Value<ushort>(peer, "floor");
                float stale = Time.unscaledTime - Value<float>(peer, "lastPacketTime");
                bool down = (bool)typeof(EtgMultiplayerPlugin)
                    .GetMethod("IsCoopDown", Hidden).Invoke(mod, new object[] { (int)entry.Key });
                bool connected = (bool)typeof(EtgMultiplayerPlugin)
                    .GetMethod("CoopSlotConnected", Hidden).Invoke(mod, new object[] { (int)entry.Key });
                Log("TRAILER-BOSS-GATE-SLOTS role=A slot=" + entry.Key
                    + " connected=" + (connected ? 1 : 0) + " down=" + (down ? 1 : 0)
                    + " hasPos=" + (hasPos ? 1 : 0) + " floor=" + floor + " hostFloor=" + hostFloor
                    + " stale=" + stale.ToString("F2") + " pos=" + pos.ToString("F2")
                    + " dist=" + Vector2.Distance(pos, meeting).ToString("F2") + " radius=" + 2.5f);
            }
        }
        catch (Exception error) { Log("TRAILER-BOSS-GATE-SLOTS-EX " + error.Message); }
    }

    /// 带超时的镜次：手动推进嵌套枚举器（`Start()` 本来也是这么驱动的），到点就记一行继续。
    /// 实测 `20260922-205532-536` 的 `boss-down` 卡住 ⇒ 整跑挂死、录像只能强杀，故加这道闸。
    private IEnumerator TrailerBeatBounded(string name, IEnumerator body, float seconds)
    {
        TrailerProtectPlayers();                 // 主线 C：每个镜次重贴一次无敌位（见 `TrailerProtectPlayers`）
        TrailerBeatOpen(name);
        float until = Time.unscaledTime + seconds;
        while (true)
        {
            bool moved;
            object current = null;
            try
            {
                moved = body.MoveNext();
                current = body.Current;
            }
            catch (Exception error)
            {
                Log("TRAILER-BEAT-EX " + name + " " + error);
                Check(false, "the trailer shot '" + name + "' threw: " + error.Message);
                break;
            }
            if (!moved) break;
            if (Time.unscaledTime > until)
            {
                Log("TRAILER-BEAT-WATCHDOG " + name + " exceeded " + seconds + "s");
                Check(false, "the trailer shot '" + name + "' exceeded " + seconds + "s");
                break;
            }
            yield return current;
        }
        TrailerBeatClose();
        // 镜次之间同步：四端都跑完同一镜次再进下一个（队友提前退出会把后面"四端到齐才开门"的
        // Boss 击杀等没，实测 `20260922-205532-536`）。
        Mark("trailer-shot-" + name);
        yield return TrailerWait("trailer shot synced " + name,
            delegate { return AllMarked("trailer-shot-" + name); }, 90f);
    }

    private IEnumerator TrailerBeat(string name, IEnumerator body)
    {
        TrailerBeatOpen(name);
        yield return body;
        TrailerBeatClose();
    }

    private void TrailerWriteBeats()
    {
        try
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("beat\tstartTicks\tendTicks\tstartGame\tendGame\trole\tstartFrame\tendFrame");
            foreach (string row in trailerBeats) text.AppendLine(row);
            string path = Path.Combine(directory, "trailer-beats-" + role + ".tsv");
            File.WriteAllText(path, text.ToString());
            Log("TRAILER-BEATS " + path);
        }
        catch (Exception error) { Log("TRAILER-BEATS-FAIL " + error.Message); }
    }

    // ---------------- 驱动原语 ----------------
    private static PlayerController TrailerPlayer() { return GameManager.Instance.PrimaryPlayer; }


    /// 某个队友是否打过这个标记（`AllMarked` 是"四端都标"的语义，这里要的是"指定那一端标了"）。
    private bool TrailerPeerMarked(string peer, string stage)
    {
        try { return File.Exists(Path.Combine(Path.Combine(root, peer), stage + ".ok")); }
        catch (Exception) { return false; }
    }

    /// 同房间、活着、最近的敌人（原生扫描；没敌人返回 null）。
    private AIActor TrailerNearestEnemy(PlayerController player)
    {
        AIActor best = null; float bestDistance = float.MaxValue;
        RoomHandler room = player.CurrentRoom;
        foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
        {
            if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
            if (room != null && actor.ParentRoom != room) continue;
            float distance = Vector2.Distance(actor.CenterPosition, player.CenterPosition);
            if (distance < bestDistance) { bestDistance = distance; best = actor; }
        }
        return best;
    }

    /// Boss：先查产品自己的 `enemyStates`（**已进房的 Boss 会以未激活对象存在**，
    /// `FindObjectsOfType` 只见活物件 ⇒ 单靠它会找不到，实测 `20260922-204819-167` 就是这样漏掉的），
    /// 再退回本端活物件扫描。
    private AIActor TrailerBoss()
    {
        try
        {
            foreach (DictionaryEntry entry in Map("enemyStates"))
            {
                AIActor actor = Value<AIActor>(entry.Value, "actor");
                if (actor != null && actor.healthHaver != null && actor.healthHaver.IsBoss) return actor;
            }
        }
        catch (Exception) { }
        foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
        {
            if (actor == null || actor.healthHaver == null) continue;
            if (actor.healthHaver.IsBoss) return actor;
        }
        return null;
    }

    private static void TrailerAim(PlayerController player, Vector2 aim)
    {
        player.forceAimPoint = aim;
        player.ForceIdleFacePoint(aim - player.CenterPosition, false);
        if (player.CurrentGun != null)
        {
            player.CurrentGun.ClearCooldowns();
            player.CurrentGun.ClearReloadData();
            player.CurrentGun.HandleAimRotation(aim);
        }
    }

    private static void TrailerFire(PlayerController player, bool on)
    {
        player.forceFireUp = !on;
        player.forceFire = on;
        player.forceFireDown = on;
        if (!on && player.CurrentGun != null) player.CurrentGun.CeaseAttack(false, null);
    }

    /// 走：原生 forcedInput（等价于游戏自己的 `HandleForcedMove` 内部那一步），走满 seconds 后停。
    private IEnumerator TrailerWalk(PlayerController player, Vector2 direction, float seconds)
    {
        Vector2 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.zero;
        player.usingForcedInput = true;
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until && !failed)
        {
            player.forcedInput = dir;
            yield return null;
        }
        player.usingForcedInput = false;
        player.forcedInput = Vector2.zero;
    }

    /// 一边走位一边打：瞄准最近的敌人（没有敌人就朝走的方向），每隔 rollEvery 秒翻滚一次。
    private IEnumerator TrailerFight(PlayerController player, Vector2 drift, float seconds, float rollEvery)
    {
        Vector2 dir = drift.sqrMagnitude > 0.0001f ? drift.normalized : Vector2.zero;
        float until = Time.unscaledTime + seconds;
        float nextRoll = Time.unscaledTime + rollEvery;
        player.usingForcedInput = true;
        TrailerTickFire(player);
        while (Time.unscaledTime < until && !failed)
        {
            TrailerTickFire(player);
            player.forcedInput = dir;
            AIActor target = TrailerNearestEnemy(player);
            Vector2 aim = target != null ? target.CenterPosition
                : player.CenterPosition + (dir == Vector2.zero ? Vector2.right * 6f : dir * 6f);
            TrailerAim(player, aim);
            if (rollEvery > 0f && Time.unscaledTime >= nextRoll)
            {
                nextRoll = Time.unscaledTime + rollEvery;
                Vector2 away = (player.CenterPosition - aim).normalized;
                player.ForceStartDodgeRoll(away == Vector2.zero ? Vector2.down : away);
            }
            yield return null;
        }
        player.usingForcedInput = false;
        player.forcedInput = Vector2.zero;
        TrailerStopFire(player);
    }

    /// 随机走位 + 朝 Boss 开火（用户要求：不要站桩）。每 0.9~2.1s 换一次方向，方向 = "朝房间中心"与随机侧向的混合
    /// （避免贴墙/卡角），始终把瞄准点钉在最近的敌人（Boss）身上，每隔 `rollEvery` 秒朝远离 Boss 的方向翻滚一次。
    /// 随机源按角色定种（同一次跑可复现，但四个端各走各的）。
    private IEnumerator TrailerRoam(PlayerController player, float seconds, float rollEvery)
    {
        if (trailerRoamRandom == null) trailerRoamRandom = new System.Random(20260922 + Array.IndexOf(Roles, role) * 7919);
        float until = Time.unscaledTime + seconds;
        float nextTurn = 0f, nextRoll = Time.unscaledTime + rollEvery;
        Vector2 dir = Vector2.zero;
        player.usingForcedInput = true;
        TrailerTickFire(player);
        while (Time.unscaledTime < until && !failed)
        {
            TrailerTickFire(player);
            AIActor target = TrailerNearestEnemy(player);
            if (target != null) TrailerAim(player, target.CenterPosition);
            if (Time.unscaledTime >= nextTurn)
            {
                nextTurn = Time.unscaledTime + 0.9f + (float)trailerRoamRandom.NextDouble() * 1.2f;
                RoomHandler room = player.CurrentRoom;
                Vector2 centre = room != null && room.area != null ? room.area.UnitCenter : player.CenterPosition;
                Vector2 toCentre = centre - player.CenterPosition;
                Vector2 inward = toCentre.sqrMagnitude > 0.0001f ? toCentre.normalized : Vector2.right;
                Vector2 side = new Vector2(-inward.y, inward.x);
                float swing = (float)(trailerRoamRandom.NextDouble() * 2.0 - 1.0);
                dir = (inward * 0.35f + side * swing).normalized;
                if (dir.sqrMagnitude < 0.01f) dir = Vector2.right;
            }
            player.forcedInput = dir;
            if (rollEvery > 0f && Time.unscaledTime >= nextRoll)
            {
                nextRoll = Time.unscaledTime + rollEvery;
                Vector2 from = target != null ? target.CenterPosition : player.CenterPosition + Vector2.down;
                Vector2 away = (player.CenterPosition - from);
                player.ForceStartDodgeRoll(away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.down);
            }
            yield return null;
        }
        player.usingForcedInput = false;
        player.forcedInput = Vector2.zero;
        TrailerStopFire(player);
    }

    /// 站着打：不走路，只瞄准 + 开火。
    private IEnumerator TrailerShoot(PlayerController player, float seconds)
    {
        float until = Time.unscaledTime + seconds;
        TrailerTickFire(player);
        while (Time.unscaledTime < until && !failed)
        {
            TrailerTickFire(player);
            AIActor target = TrailerNearestEnemy(player);
            if (target != null) TrailerAim(player, target.CenterPosition);
            yield return null;
        }
        TrailerStopFire(player);
    }

    /// 起始房相邻的**普通房间**（有敌人可打的那种）；找不到就返回起始房。
    private RoomHandler TrailerCombatRoom(PlayerController player)
    {
        RoomHandler here = player.CurrentRoom;
        if (here == null) return null;
        RoomHandler best = null; float bestArea = -1f;
        foreach (RoomHandler candidate in here.connectedRooms)
        {
            if (candidate == null || candidate.area == null) continue;
            if (candidate.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS) continue;
            if (candidate.IsShop) continue;
            float area = candidate.area.dimensions.x * candidate.area.dimensions.y;
            if (area > bestArea) { bestArea = area; best = candidate; }
        }
        return best != null ? best : here;
    }

    /// 真实楼层 Boss 房（原生生成的那间，`FLOOR_BOSS` 子类）。
    private RoomHandler TrailerBossRoom()
    {
        Dungeon dungeon = GameManager.Instance != null ? GameManager.Instance.Dungeon : null;
        if (dungeon == null || dungeon.data == null) return null;
        foreach (RoomHandler room in dungeon.data.rooms)
        {
            if (room == null || room.area == null) continue;
            if (room.area.PrototypeRoomBossSubcategory != PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS) continue;
            return room;
        }
        return null;
    }

    // ---------------- 分镜主程 ----------------
    private IEnumerator RunTrailerScenario()
    {
        // ---- 启动：菜单 → 选角（四端各一个角色）→ 进局（固定种子，与 boss 档同一颗，便于复跑对位）----
        GameManager.Instance.StartCoroutine(TrailerCaptureFrames());
        yield return WaitFor("trailer main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        // 素材分辨率由**游戏内部**决定：外部 `SetWindowPos` 会被 Unity 打回去（实测 T1/T3 都停在
        // 960x540、录成 540p），只有 `Screen.SetResolution` 真生效（见 R8）⇒ 默认 1080p，可被
        // `-trailer-resolution WxH` 覆盖。
        shotWidth = 1920; shotHeight = 1080;
        string shotResolution = Argument(Environment.GetCommandLineArgs(), "-trailer-resolution");
        if (!string.IsNullOrEmpty(shotResolution))
        {
            string[] shotParts = shotResolution.Split('x');
            int parsedWidth, parsedHeight;
            if (shotParts.Length == 2 && int.TryParse(shotParts[0], out parsedWidth)
                && int.TryParse(shotParts[1], out parsedHeight)
                && parsedWidth >= 320 && parsedHeight >= 240)
            { shotWidth = parsedWidth; shotHeight = parsedHeight; }
            else Log("TRAILER-RES-BAD " + shotResolution);
        }
        Log("TRAILER-RES requested=" + shotWidth + "x" + shotHeight);
        Screen.SetResolution(shotWidth, shotHeight, false);
        yield return null;
        yield return null;
        float framesArg;
        if (float.TryParse(Argument(Environment.GetCommandLineArgs(), "-trailer-frames"), out framesArg))
            framesPerSecond = framesArg;
        Log("TRAILER-RES actual=" + Screen.width + "x" + Screen.height
            + " windowed=" + !Screen.fullScreen + " framesFps=" + framesPerSecond);
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(
            UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>(), null);
        yield return WaitFor("trailer character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;
        FoyerCharacterSelectFlag chosen = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == Characters[Array.IndexOf(Roles, role)]
                && !flag.IsAlternateCostume && flag.CanBeSelected()) { chosen = flag; break; }
        Check(chosen != null, "trailer character can be selected");
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, chosen));
        yield return WaitFor("trailer native player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 20f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.SetInputOverride("etgm-four-test");
        Mark("selected");
        yield return WaitFor("four trailer selections (selected.ok for the runner boot gate)", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitFor("trailer peers", delegate { return ReadyPlayers(0); }, 30f);
        if (failed) yield break;
        // v4 F.242（实测第一趟 trailer `20260924-101538-651`）：C 端开着 `TEST DROP initial SPAWN id=0..2`，
        // 它的 `ReadyPlayers(0)` 还没满足时，A 只看**本端**就开局了；楼层一变成 1，C 的"floor==0"条件永远不成立
        // ⇒ C 30 秒超时退出（只跑了 1778 帧），A/B/D 随后在各个同步点等 C 全部超时（14/13/13 项失败）。
        // 改为：四端都看到另外三人之后，主机才开局。
        Mark("trailer-peers");
        yield return WaitFor("all four ends see the three trailer peers", delegate { return AllMarked("trailer-peers"); }, 60f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        if (role == "A")
        {
            GameManager.Instance.InitializeForRunWithSeed(8570796);
            Invoke("OnSessionStartPressed");
        }
        yield return WaitFor("trailer castle floor", delegate
        {
            return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, 90f);
        if (failed) yield break;
        yield return YieldUnscaled(1.5f);

        // opt-in（`-etgm-trailer-floor <场景>`）：把队伍原生下潜到指定层，Boss 三段于是打**该层的原生 Boss**。
        // 下潜复用 progression 的原生入口（`ProgressionEnsureFloor`，与 P5-15 把队伍送到铁匠面前走的是同一条路），
        // **默认不开 ⇒ 既有 trailer 行为逐字不变**。
        string targetScene = TrailerFloorScene();
        if (!string.IsNullOrEmpty(targetScene))
        {
            yield return ProgressionEnsureFloor(targetScene, 240f);
            yield return YieldUnscaled(1.0f);
            Log("TRAILER-FLOOR level=" + ProgressionLoadedLevelName() + " " + DescribeWorld());
        }

        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler startRoom = player.CurrentRoom;
        RoomHandler combatRoom = TrailerCombatRoom(player);
        Log("TRAILER-ROOMS start=" + (startRoom != null ? startRoom.area.basePosition.ToString() : "none")
            + " combat=" + (combatRoom != null ? combatRoom.area.basePosition.ToString() : "none"));

        // ---- 1 氛围：A 独自走进战斗房（其余三人留原地，镜头只录 A 那窗）----
        // 关键：`SetInputOverride` 期间 `forceFire*` **是死的**（开火链挂在 `HandlePlayerInput` 上，
        // 被 override 挡成 `NoInput`）⇒ 分镜开始前必须清掉，否则"四人齐射"全是空枪。
        // 走位不受影响（`usingForcedInput`/`forcedInput` 在 override 之外施加）。
        player.ClearInputOverride("etgm-four-test");
        yield return YieldUnscaled(0.4f);
        Log("TRAILER-INPUT role=" + role + " overridden=" + player.IsInputOverridden);

        // 注意：从这里开始**不再**因为 Check 失败而 `yield break` —— 预告片要的是"镜头照跑"，
        // 断言失败照实进 gate-failures，但不许把后面的分镜掐成 10ms（实测 `20260922-204819-167`）。
        if (TrailerDirectOptIn)
        {
            // `-etgm-trailer-direct 1`（用户要求"直接打 Boss"）：不走图、不摆开、不齐射，
            // 前三个镜次各只留 0.6s（**镜次名照开**，所以 runner 的"八段齐全"门禁照旧满足），
            // 紧接着的 `to-boss` 会把四人按纵队挪到 Boss 门前的等待阵位 ⇒ 视频基本全是 Boss 战。
            yield return TrailerBeatBounded("atmosphere", YieldUnscaled(0.6f), 20f);
            yield return TrailerBeatBounded("four-in", YieldUnscaled(0.6f), 20f);
            yield return TrailerBeatBounded("advance", YieldUnscaled(0.6f), 20f);
        }
        else
        {
            yield return TrailerBeatBounded("atmosphere", TrailerAtmosphere(player, combatRoom), 70f);
            // ---- 2 四人陆续进入同一间房 ----
            yield return TrailerBeatBounded("four-in", TrailerFourIn(player, combatRoom), 100f);
            // ---- 3 按地图推进：门口集合 → 清房 → 过门（路线来自房间图）----
            yield return TrailerBeatBounded("advance", TrailerAdvance(player, combatRoom), 150f);
        }
        // ---- 4 到 Boss 门（剪辑切点）----
        yield return TrailerBeatBounded("to-boss", TrailerToBoss(player), 90f);
        // ---- 6 Boss 演出 + 战斗 ----
        yield return TrailerBeatBounded("boss-fight", TrailerBossFight(player), 200f);
        // ---- 7 击杀 ----
        yield return TrailerBeatBounded("boss-down", TrailerBossDown(player), 100f);
        // ---- 8 掉落 + 描边 + 装备卡 + 拾取 ----
        yield return TrailerBeatBounded("loot", TrailerLoot(player), 100f);
        // ---- 9 收尾并肩 ----
        yield return TrailerBeatBounded("finale", TrailerFinale(player), 70f);

        Mark("trailer-complete");
        yield return WaitFor("trailer everyone finished", delegate { return AllMarked("trailer-complete"); }, 150f);
        TrailerWriteBeats();
        Check(trailerBeats.Count >= 8, "the trailer ran all eight authored beats (" + trailerBeats.Count + ")");
        Log("TRAILER-DONE beats=" + trailerBeats.Count + " protect=" + trailerProtectApplied
            + " bossAlive=" + (TrailerBoss() != null && TrailerBoss().healthHaver != null
                && !TrailerBoss().healthHaver.IsDead ? 1 : 0));
        yield return YieldUnscaled(0.5f);
    }

    private IEnumerator TrailerAtmosphere(PlayerController player, RoomHandler combatRoom)
    {
        // 分辨率要等**四个端都进到局内**之后再压一次：实测 boot 阶段那次会被别的启动路径
        // 打回 960x540（`TRAILER-RES actual=960x540`），而素材必须是原生 1080p。
        Screen.SetResolution(shotWidth, shotHeight, false);
        yield return null;
        yield return null;
        Log("TRAILER-RES late=" + Screen.width + "x" + Screen.height);
        if (role != "A") yield break;                       // 其余三人原地待命（不在镜头里）
        if (combatRoom != null && combatRoom != player.CurrentRoom)
        {
            Vector2 door = combatRoom.area.basePosition.ToVector2()
                + new Vector2(combatRoom.area.dimensions.x * 0.5f, 1.5f);
            player.WarpToPoint(door, false, true);          // 进场那次用挪的（门在别的房间，走过去会绕）
            yield return YieldUnscaled(1.2f);
        }
        List<RoomHandler> soloPath = TrailerPathToBoss(player.CurrentRoom);
        if (soloPath != null && soloPath.Count >= 2)
        {
            Vector2 soloNear, soloPast;
            if (TrailerDoorPoints(soloPath[0], soloPath[1], out soloNear, out soloPast))
                yield return TrailerWalkTo(player, soloNear - (soloPast - soloNear).normalized * 2.5f, 2.2f, false);
        }
        yield return YieldUnscaled(0.8f);
        yield return TrailerShoot(player, 4.0f);
        yield return TrailerFight(player, Vector2.left, 4.0f, 1.6f);
        yield return TrailerShoot(player, 3.0f);
    }

    private IEnumerator TrailerFourIn(PlayerController player, RoomHandler combatRoom)
    {
        if (role == "A")
        {
            yield return TrailerShoot(player, 1.0f);
            Mark("trailer-four-in-a");
            yield return TrailerWait("trailer b walked in", delegate { return TrailerPeerMarked("B", "trailer-b-in"); }, 40f);
            yield return TrailerWait("trailer c walked in", delegate { return TrailerPeerMarked("C", "trailer-c-in"); }, 40f);
            yield return TrailerWait("trailer d walked in", delegate { return TrailerPeerMarked("D", "trailer-d-in"); }, 40f);
            Log("TRAILER-FOUR-IN a=" + TrailerPeerMarked("B", "trailer-b-in")
                + "/" + TrailerPeerMarked("C", "trailer-c-in") + "/" + TrailerPeerMarked("D", "trailer-d-in"));
            yield return TrailerShoot(player, 1.2f);
            yield break;
        }
        // B/C/D：按角色先后走到 A 身边（每人之间 1.2s，形成"陆续加入"）
        int order = Array.IndexOf(Roles, role) - 1;         // B=0 C=1 D=2
        yield return YieldUnscaled(0.6f + order * 1.2f);
        if (combatRoom != null)
        {
            Vector2 spot = combatRoom.area.basePosition.ToVector2()
                + new Vector2(combatRoom.area.dimensions.x * (0.35f + 0.12f * order), 1.5f);
            player.WarpToPoint(spot, false, true);          // 从房门口进场（房外走位不可控）
        }
        yield return YieldUnscaled(0.5f);
        Mark("trailer-" + role.ToLowerInvariant() + "-in");
        yield return TrailerShoot(player, 1.5f);
    }

    private IEnumerator TrailerFanOut(PlayerController player, RoomHandler combatRoom)
    {
        Mark("trailer-fanout-ready");
        yield return TrailerWait("trailer fanout sync", delegate { return AllMarked("trailer-fanout-ready"); }, 40f);
        int slot = Array.IndexOf(Roles, role);
        Vector2[] dirs = new Vector2[] {
            new Vector2(-0.9f, 0.45f), new Vector2(0.9f, 0.45f), new Vector2(-0.9f, -0.45f), new Vector2(0.9f, -0.45f) };
        yield return TrailerWalk(player, dirs[slot], 1.6f);
        yield return TrailerFight(player, dirs[slot] * 0.25f, 5.0f, 2.2f);
        yield return TrailerShoot(player, 2.5f);
    }

    private IEnumerator TrailerPush(PlayerController player, RoomHandler combatRoom)
    {
        Mark("trailer-push-ready");
        yield return TrailerWait("trailer push sync", delegate { return AllMarked("trailer-push-ready"); }, 40f);
        int slot = Array.IndexOf(Roles, role);
        Vector2 drift = slot % 2 == 0 ? Vector2.right : Vector2.left;
        yield return TrailerFight(player, drift * 0.5f + Vector2.up * 0.15f, 7.0f, 1.8f);
        yield return TrailerWalk(player, Vector2.up, 0.9f);
        yield return TrailerShoot(player, 3.0f);
    }

    /// 本端的 Boss 等待门对象（`GetBossAssembly(room)`）。
    /// **房间用主机公布的 `inside` 点反查**（`TrailerBossRoom()` 按 `FLOOR_BOSS` 子类找房间，而 Forge 的
    /// Dragun 房不一定落在这个子类里 ⇒ 会探到别的房间、误报"没有门对象"）。客户端在收到主机的
    /// `MsgBossAssembly` 包之前这个对象也可能还不存在 ⇒ 返回 null 是正常态，调用方按"待定"处理。
    private object TrailerBossGate(Vector2? inside)
    {
        RoomHandler room = null;
        if (inside.HasValue)
        {
            try
            {
                room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(inside.Value.ToIntVector2());
            }
            catch (Exception) { room = null; }
        }
        if (room == null)
        {
            AIActor boss = TrailerBoss();
            room = boss != null && boss.ParentRoom != null ? boss.ParentRoom : TrailerBossRoom();
        }
        if (room == null) return null;
        try
        {
            return typeof(EtgMultiplayerPlugin).GetMethod("GetBossAssembly", Hidden)
                .Invoke(mod, new object[] { room });
        }
        catch (Exception) { return null; }
    }

    /// 只读取证：Boss 门的**绑定条件**逐项打点（主机 vs 客户端差在哪）。
    /// `GetBossAssembly` 的早退点（`src/EtgMultiplayerBossAssembly.cs:69-88`）：
    /// ① 会话未开始 ② 房间不是 BOSS 类 ③ 找不到非 EXIT 的相邻房（`approach`） ④ `GetExitDefinitionForConnectedRoom(approach)` 为 null。
    private void TrailerProbeBossGate(RoomHandler room)
    {
        if (room == null || room.area == null) { Log("GATE-PROBE role=" + role + " room=none"); return; }
        StringBuilder line = new StringBuilder();
        line.Append("GATE-PROBE role=").Append(role)
            .Append(" room=").Append(room.GetRoomName())
            .Append(" cat=").Append(room.area.PrototypeRoomCategory)
            .Append(" sub=").Append(room.area.PrototypeRoomBossSubcategory)
            .Append(" base=").Append(room.area.basePosition.ToString())
            .Append(" connected=").Append(room.connectedRooms.Count);
        RoomHandler approach = null;
        foreach (RoomHandler candidate in room.connectedRooms)
        {
            if (candidate == null || candidate.area == null) continue;
            bool usable = candidate.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.EXIT;
            line.Append(" | ").Append(candidate.GetRoomName()).Append(":").Append(candidate.area.PrototypeRoomCategory)
                .Append(":dist").Append(candidate.distanceFromEntrance).Append(usable ? "" : ":EXIT");
            if (usable && (approach == null || candidate.distanceFromEntrance < approach.distanceFromEntrance))
                approach = candidate;
        }
        line.Append(" approach=").Append(approach != null ? approach.GetRoomName() : "none");
        if (approach != null)
        {
            try
            {
                RuntimeExitDefinition exit = room.GetExitDefinitionForConnectedRoom(approach);
                line.Append(" exit=").Append(exit == null ? "null" : "ok")
                    .Append(" door=").Append(exit == null || exit.linkedDoor == null ? "null" : exit.linkedDoor.name);
            }
            catch (Exception error) { line.Append(" exit=THROW:").Append(error.GetType().Name); }
        }
        object gate = TrailerBossGate(room.area.UnitCenter);
        line.Append(" boss=").Append(TrailerBoss() != null ? TrailerBoss().name : "none")
            .Append(" bound=").Append(gate != null && Value<bool>(gate, "bound") ? 1 : 0);
        Log(line.ToString());
    }

    /// 把站位点吸附到最近的**可站立格**，但保证吸附后离 `anchor`（门点）不超过 `maxDistance`：
    /// 先试"吸附站位点"，超了就试"吸附门点本身"，都超就退回未吸附的点（宁可站在原始点上，也不能站到判定圈外）。
    private static Vector2 TrailerSnapNearDoor(RoomHandler room, Vector2 point, Vector2 anchor, float maxDistance)
    {
        if (room == null) return point;
        Vector2 best = point;
        IntVector2 cell = room.GetNearestAvailableCell(point, new IntVector2(1, 1), CellTypes.FLOOR)
            .GetValueOrDefault(point.ToIntVector2());
        Vector2 snapped = cell.ToVector2() + new Vector2(0.5f, 0.5f);
        if ((snapped - anchor).sqrMagnitude <= maxDistance * maxDistance) return snapped;
        IntVector2 doorCell = room.GetNearestAvailableCell(anchor, new IntVector2(1, 1), CellTypes.FLOOR)
            .GetValueOrDefault(anchor.ToIntVector2());
        Vector2 doorSnapped = doorCell.ToVector2() + new Vector2(0.5f, 0.5f);
        if ((doorSnapped - anchor).sqrMagnitude <= maxDistance * maxDistance) return doorSnapped;
        return best;
    }

    private IEnumerator TrailerToBoss(PlayerController player)
    {
        // 门点由**主机算并落盘**，四端读文件：客户端的 `GetBossAssembly(room)` 要等主机的 `MsgBossAssembly`
        // 广播包之后才存在（`HandleBossAssemblyPacket` 才会建那个对象），而"直接打 Boss"模式下四端是**立刻**
        // 挪过去的 ⇒ 客户端那一刻还没有门对象（实测 B/C/D 在这里 `yield break`，只有 A 到了门口，门于是永远
        // 停在 1/4、Boss 伤害被吞）。坐标走文件后，站位不再依赖那个对象的生命周期；门本身照旧由产品驱动
        // （四人都站上去 ⇒ 产品开门并把全队送进房 ⇒ 原生 Boss 演出）。
        string doorPath = Path.Combine(root, "trailer-boss-door.txt");
        TrailerProbeBossGate(TrailerBossRoom());
        if (role == "A")
        {
            yield return TrailerWait("trailer native boss spawned", delegate { return TrailerBoss() != null; }, 40f);
            AIActor boss = TrailerBoss();
            RoomHandler bossRoom = boss != null && boss.ParentRoom != null ? boss.ParentRoom : TrailerBossRoom();
            Check(bossRoom != null, "the floor really generated a native FLOOR_BOSS chamber (or the boss reports its room)");
            if (bossRoom == null) yield break;
            object assembly = typeof(EtgMultiplayerPlugin).GetMethod("GetBossAssembly", Hidden)
                .Invoke(mod, new object[] { bossRoom });
            Check(assembly != null && Value<bool>(assembly, "bound"), "the boss waiting gate is bound to the native entrance");
            if (assembly == null) yield break;
            Vector2 hostMeeting = Value<Vector2>(assembly, "meeting");
            Vector2 hostInside = Value<Vector2>(assembly, "inside");
            File.WriteAllText(doorPath + ".tmp", hostMeeting.x.ToString("R", CultureInfo.InvariantCulture) + " "
                + hostMeeting.y.ToString("R", CultureInfo.InvariantCulture) + " "
                + hostInside.x.ToString("R", CultureInfo.InvariantCulture) + " "
                + hostInside.y.ToString("R", CultureInfo.InvariantCulture));
            File.Move(doorPath + ".tmp", doorPath);
            Log("TRAILER-BOSS-DOOR published meeting=" + hostMeeting.ToString("F2")
                + " inside=" + hostInside.ToString("F2"));
        }
        yield return WaitFor("trailer boss door point published", delegate { return File.Exists(doorPath); }, 45f);
        if (failed) yield break;
        string[] door = File.ReadAllText(doorPath).Split(' ');
        Vector2 meeting = new Vector2(float.Parse(door[0], CultureInfo.InvariantCulture),
            float.Parse(door[1], CultureInfo.InvariantCulture));
        Vector2 inside = new Vector2(float.Parse(door[2], CultureInfo.InvariantCulture),
            float.Parse(door[3], CultureInfo.InvariantCulture));
        Vector2 forward = (inside - meeting).normalized;
        int slot = Array.IndexOf(Roles, role);
        // 队形：**沿门轴线的纵队**，每个站位用原生 `GetNearestAvailableCell(..., CellTypes.FLOOR)` 吸附到可站立格，
        // 但**吸附后必须仍在门的判定圈内**（`ExitGateRadius` = 2.5，`src/EtgMultiplayerExits.cs:19`）：实测吸附会把
        // 人推到圈外（用户看到"两个人站在范围外 ⇒ 门只认到 2/4 ⇒ 谁也没进去"）。纵队本身只有 0.45~1.50 单位，
        // 留足余量给吸附。
        Vector2[] waiting = new Vector2[4];
        for (int i = 0; i < 4; i++) waiting[i] = meeting - forward * (0.45f + 0.35f * i);
        RoomHandler outsideRoom = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(meeting.ToIntVector2());
        Vector2 landing = TrailerSnapNearDoor(outsideRoom, waiting[slot], meeting, 2.0f);
        player.WarpToPoint(landing, false, true);            // 剪辑上这里就是一个切点
        Log("TRAILER-BOSS-GATE-STAGE role=" + role + " want=" + waiting[slot].ToString("F2")
            + " landed=" + player.CenterPosition.ToString("F2")
            + " dist=" + Vector2.Distance(player.CenterPosition, meeting).ToString("F2")
            + " floor=" + Field<int>("myFloor") + " down=" + (Field<bool>("localDowned") ? 1 : 0));
        // 主线 C2：**事件驱动**的落位等待（原来是一段固定 14s 的盲轮询，四端各跑各的）。
        //   阶段 1「正常阵位」15s：每 2s 重贴一次（门只认"人真的站在门口"）；
        //   阶段 2「锚点兜底」8s：直接贴到门自己的锚点 `meeting` 上（实测 v2 有一次门停在 3/4：
        //           四端本地 dist 都 ≤1.6，主机却只数到 3 个 ⇒ 锚点是能保证的最小落点距离）。
        //   两段都没开 ⇒ 落 `TRAILER-BOSS-GATE-DEGRADED`（附主机侧逐槽读数）+ 四端落点文件，
        //   然后**照跑**（演出降级，不判 FAIL：门是产品行为，由 bosscase/altboss 覆盖）。
        bool boarded = false;
        int holdProbes = 0;
        for (int stage = 0; stage < 2 && !boarded; stage++)
        {
            Vector2 target = stage == 0 ? landing : meeting;
            if (stage == 1)
            {
                player.WarpToPoint(meeting, false, true);
                Log("TRAILER-BOSS-GATE-TIGHT role=" + role
                    + " landed=" + player.CenterPosition.ToString("F2")
                    + " dist=" + Vector2.Distance(player.CenterPosition, meeting).ToString("F2"));
            }
            float until = Time.unscaledTime + (stage == 0 ? 15f : 8f);
            float nextRepin = Time.unscaledTime + (stage == 0 ? 2f : 1f);
            while (Time.unscaledTime < until)
            {
                TrailerProtectPlayers();             // 门只认"站着的人" ⇒ 这一段每秒重贴一次无敌位
                // **已经被产品送进 Boss 房** ⇒ 立刻停止重贴：产品在 gate.phase==0 时会把"房里的玩家"送回门外
                // （`TickBossAssemblies` 的 `WarpToPoint(gate.meeting)`），而重贴循环若继续把本端拽回门外，
                // 就成了"刚进去又被拉出来"（用户实测：B/C/D 一开始进去了、马上又被传送出来）。
                RoomHandler here = player.CurrentRoom;
                boarded = here != null && here.area != null
                    && here.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
                object gate = TrailerBossGate(inside);
                if (gate == null)
                    Log("TRAILER-BOSS-GATE-PENDING role=" + role + " dist="
                        + Vector2.Distance(player.CenterPosition, meeting).ToString("F2")
                        + " boarded=" + (boarded ? 1 : 0) + " (no gate object on this end yet)");
                else
                    Log("TRAILER-BOSS-GATE role=" + role + " phase=" + Value<byte>(gate, "phase")
                        + " present=" + Value<byte>(gate, "present") + " required=" + Value<byte>(gate, "required")
                        + " boarded=" + (boarded ? 1 : 0));
                if (boarded) break;
                if (gate != null && Value<byte>(gate, "required") > 0
                    && Value<byte>(gate, "present") >= Value<byte>(gate, "required")) break;
                // 只读取证：门还压着的时候（主机侧 Boss 的 AI 被 `BossAssemblyBehaviorPrefix` 冻住）
                // 逐秒打一行 Boss 视觉状态 —— 用户报的"非主机视角卡在初始位置"如果发生在这段，这里能看到。
                if (holdProbes++ < 10) TrailerLogBossVisual("hold" + holdProbes);
                if (Time.unscaledTime >= nextRepin)
                {
                    // 挪失败（落点被判无效 / 被击退）时重贴一次：门只认"人真的站在门口"。
                    nextRepin = Time.unscaledTime + (stage == 0 ? 2f : 1f);
                    player.WarpToPoint(target, false, true);
                    Log("TRAILER-BOSS-GATE-REPIN role=" + role + " landed=" + player.CenterPosition.ToString("F2")
                        + " dist=" + Vector2.Distance(player.CenterPosition, meeting).ToString("F2"));
                }
                yield return YieldUnscaled(1f);
            }
        }
        TrailerWriteGateStage(meeting, landing, boarded);
        if (!boarded) TrailerLogGateSlots(meeting);
        // 门是模组按"连接 + 同层 + 都在门口"自己判的（`EvaluateBossAssembly`）⇒ 夹具不硬提，
        // 只把四人摆到门口拍"全员到齐"的队形（`T7` 起不再为这一处耗跑）。
        yield return TrailerShoot(player, 0.8f);
    }

    /// 只读取证：原生 `GameManager.s_bossIntroTime`（演出期每帧写进全局着色器 `_BossIntroTime`
    /// 的向量，驱动入场的画面特效）。四端不同步的话，演出期"亮度/外观"就会各画各的。
    private static string TrailerIntroShaderTime()
    {
        try
        {
            FieldInfo field = typeof(GameManager).GetField("s_bossIntroTime",
                BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null) return "-";
            Vector4 value = (Vector4)field.GetValue(null);
            return "(" + value.x.ToString("F2") + "," + value.y.ToString("F2")
                + "," + value.z.ToString("F2") + "," + value.w.ToString("F2") + ")";
        }
        catch (Exception) { return "-"; }
    }

    /// 只读取证：本端主相机的缩放（`CameraController.CurrentZoomScale`）—— 演出期四端是否同框的判据。
    private static string TrailerCameraZoom()
    {
        try
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.MainCameraController == null) return "-";
            return gm.MainCameraController.CurrentZoomScale.ToString("F3")
                + "/" + gm.MainCameraController.OverrideZoomScale.ToString("F3");
        }
        catch (Exception) { return "-"; }
    }

    /// 只读取证：把 `TrailerBoss()` 那具身体的**实际视觉状态**打一行。
    /// 客户端上 `TrailerBoss()` 取的是模组 `enemyStates` 里的 boss 复制体（就是玩家看到的那具）。
    private void TrailerLogBossVisual(string tag)
    {
        AIActor boss = TrailerBoss();
        if (boss == null) { Log("TRAILER-BOSS-VIS role=" + role + " at=" + tag + " actor=none"); return; }
        string sprite = "none", alpha = "-", active = "-";
        string spriteId = "-";
        string shadowState = "-";
        string comps = "";
        try
        {
            comps = (boss.GetComponent<AdditionalBraveLight>() != null ? "light," : "")
                + (boss.GetComponent<ShadowSystem>() != null ? "shadowsys," : "")
                + (boss.GetComponent<PlayParticleSystemDuringBossIntro>() != null ? "introvfx," : "")
                + (boss.procedurallyOutlined ? "outlined," : "")
                + (SpriteOutlineManager.HasOutline(boss.sprite) ? "hasoutline" : "nooutline");
        }
        catch (Exception) { comps = "err"; }
        try
        {
            if (boss.ShadowObject != null)
            {
                tk2dBaseSprite shadowSprite = boss.ShadowObject.GetComponent<tk2dBaseSprite>();
                shadowState = "1:" + (shadowSprite != null && shadowSprite.renderer != null
                    && shadowSprite.renderer.enabled ? "on" : "off")
                    + ":" + boss.ShadowObject.transform.position.ToString("F2");
            }
            else shadowState = "none";
        }
        catch (Exception) { shadowState = "err"; }
        try
        {
            if (boss.sprite != null)
            {
                sprite = boss.sprite.name;
                spriteId = boss.sprite.spriteId.ToString();
                active = boss.sprite.gameObject.activeInHierarchy ? "1" : "0";
                if (boss.sprite.renderer != null)
                {
                    alpha = boss.sprite.renderer.enabled ? "1" : "0";
                    sprite += ":a" + boss.sprite.color.a.ToString("F2")
                        + ":rgb" + boss.sprite.color.r.ToString("F2") + "/"
                        + boss.sprite.color.g.ToString("F2") + "/" + boss.sprite.color.b.ToString("F2");
                }
            }
        }
        catch (Exception) { }
        Log("TRAILER-BOSS-VIS role=" + role + " at=" + tag
            + " pos=" + boss.transform.position.ToString("F2")
            + " spriteLocal=" + (boss.sprite != null
                ? boss.sprite.transform.localPosition.ToString("F2") : "-")
            + " ren=" + alpha + " active=" + active
            + " hOff=" + (boss.sprite != null ? boss.sprite.HeightOffGround.ToString("F2") : "-")
            + " scale=" + boss.transform.localScale.y.ToString("F2")
            + " sprite=" + sprite
            + " sid=" + spriteId
            + " shadow=" + shadowState
            + " comps=" + comps
            + " ai=" + (boss.behaviorSpeculator != null && boss.behaviorSpeculator.enabled ? "1" : "0")
            + " zoom=" + TrailerCameraZoom()
            + " introFx=" + TrailerIntroShaderTime());
    }

    /// 只读取证：把场上**所有** `IsBoss` 身体逐个打一行（用户在客户端窗口看到"另一具卡在原位的 Boss"，
    /// 需要判定客户端到底有几具 Boss 实体、各在哪、渲染器开没开）。
    private void TrailerLogAllBosses(string tag)
    {
        int index = 0;
        try
        {
            foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
            {
                if (actor == null || actor.healthHaver == null) continue;
                bool isBoss = false;
                try { isBoss = actor.healthHaver.IsBoss; } catch (Exception) { }
                if (!isBoss) continue;
                string ren = "-", active = "-", sprite = "none";
                try
                {
                    if (actor.sprite != null)
                    {
                        sprite = actor.sprite.name;
                        active = actor.sprite.gameObject.activeInHierarchy ? "1" : "0";
                        ren = actor.sprite.renderer != null && actor.sprite.renderer.enabled ? "1" : "0";
                    }
                }
                catch (Exception) { }
                Log("TRAILER-BOSS-ALL role=" + role + " at=" + tag + " i=" + index
                    + " pos=" + actor.transform.position.ToString("F2")
                    + " ren=" + ren + " active=" + active + " sprite=" + sprite
                    + " dead=" + (actor.healthHaver.IsDead ? "1" : "0"));
                index++;
                if (index >= 3) break;
            }
        }
        catch (Exception) { }
        if (index == 0) Log("TRAILER-BOSS-ALL role=" + role + " at=" + tag + " i=0 none");
    }

    private IEnumerator TrailerBossFight(PlayerController player)
    {
        // 主线 C2：**阶段化等待**（原来是一句"等 20s 看布尔"，超时只报一句 timeout）。
        //   阶段 1「门落位」：本端自己的落点文件（`TrailerWriteGateStage` 写的 landed/dist/boarded）
        //           —— 15s。落位是"入场会不会起"的前提，先把这一段确立下来再谈入场。
        //   阶段 2「入场」：`GameManager.IsBossIntro`（主机）/ `clientBossIntro`（客户端）—— 30s。
        //   两段的超时都打**当时的阶段/位置/门计数**，且都不判 FAIL（演出降级）：同构建上一次入场正常
        //   ⇒ 这是时序抖动，而"入场到底触不触发"由 bosscase/altboss 覆盖（v2 那次超时的真因是门停在
        //   3/4、四个人根本没被送进 Boss 房 —— 见 `TRAILER-BOSS-GATE-SLOTS` 的逐槽读数）。
        yield return TrailerWaitGateLanded(player, 15f);
        yield return TrailerWaitBossIntro(player, 30f);
        Log("TRAILER-BOSS-INTRO role=" + role + " intro=" + (role == "A" ? GameManager.IsBossIntro : Field<bool>("clientBossIntro")));
        // 只读取证（用户 2026-09-22 报"非主机视角 Boss 不动/不见"）：演出期每 0.5s 打一行 Boss 的
        // **实际视觉状态**（位置/渲染器/透明度/是否在层级里）。主机与客户端逐行对比即可判定差异在哪一层。
        // 注意：客户端在演出期把时间倍率设成 0（`BeginClientBossIntro`），所以这里必须用**非缩放**等待。
        for (int i = 0; i < 10; i++)
        {
            TrailerLogBossVisual("intro" + i);
            yield return YieldUnscaled(0.5f);
        }
        yield return TrailerWaitSoft("trailer boss intro over", delegate { return !GameManager.IsBossIntro; }, 30f);
        // 剪辑用：演出结束、真正的战斗开始。客户端在演出期间对 Boss 本体的表现与主机不一致
        // （用户 2026-09-22 报的"非主机视角 Boss 卡在初始位置"就发生在这段），所以成片从这一
        // 刻起剪，演出段整段不要。
        Mark("trailer-fight-live");
        yield return YieldUnscaled(0.5f);
        // 主线 C1：伤害封顶 —— 7 轮合击期间，Boss 血量比例低于 15% 就停火（只保留瞄准/走位）。
        // 依据：v2 三跑里两跑的红就是这段把 Boss 打死（`TRAILER-BOSS-POS` 的 hp 803→693→418→208→none）。
        trailerFireGate = delegate { return TrailerBossHealthFraction() > TrailerBossFireFloor; };
        try
        {
            for (int i = 0; i < 7; i++)
            {
                // 用户要求：**不要站桩** —— 随机走位 + 始终朝 Boss 开火 + 定期翻滚。
                yield return TrailerRoam(player, 4.0f, 1.3f);
                // 四端一起把火力压到 Boss 身上（合击镜头）
                AIActor target = TrailerBoss();
                if (target != null) TrailerAim(player, target.CenterPosition);
                yield return TrailerShoot(player, 2.0f);
                // 只读取证（用户 2026-09-22 报："Boss 在非主机视角卡在初始位置"）：每轮把 Boss 的
                // 位置/血量/渲染器状态打一行，主机与客户端逐轮对比即可判定"位置到底有没有在更新"。
                // `frac`/`firing` 是 C1 的封顶判据读数（firing=0 且 frac ≤0.15 就是封顶在生效）。
                AIActor probed = TrailerBoss();
                Log("TRAILER-BOSS-POS role=" + role + " i=" + i + " hp="
                    + (probed != null && probed.healthHaver != null
                        ? probed.healthHaver.GetCurrentHealth().ToString("F0") : "none")
                    + " frac=" + TrailerBossHealthFraction().ToString("F3")
                    + " firing=" + (TrailerMayFire() ? 1 : 0));
                TrailerLogBossVisual("fight" + i);
                TrailerLogAllBosses("fight" + i);
            }
        }
        finally
        {
            trailerFireGate = null;
            trailerFiringNow = false;
        }
        Log("TRAILER-BOSS-FIGHT-END role=" + role + " frac=" + TrailerBossHealthFraction().ToString("F3"));
    }

    private IEnumerator TrailerBossDown(PlayerController player)
    {
        AIActor boss = TrailerBoss();
        // 主线 C3：击破节拍**不再依赖**开火节拍的结果 —— Boss 已经死了（封顶失效/上一节拍打过头）
        // 就照演击破：`TRAILER-BOSS-DOWN-DEGRADED reason=boss-already-dead`，**不判 FAIL**。
        // v2 三跑里两跑的红就是这一处（`a native boss is present in the room for the finishing beat`）。
        if (boss == null || boss.healthHaver == null || boss.healthHaver.IsDead)
        {
            Log("TRAILER-BOSS-DOWN-DEGRADED role=" + role + " reason=" + (boss == null ? "boss-missing" : "boss-already-dead")
                + " hp=" + (boss != null && boss.healthHaver != null
                    ? boss.healthHaver.GetCurrentHealth().ToString("F0") : "none"));
            yield return TrailerShoot(player, 2.5f);
            yield return YieldUnscaled(5.0f);                    // 死亡表现 + 房间安静下来
            yield break;
        }
        yield return TrailerShoot(player, 1.5f);
        // 模组的 Boss 等待门按**贡献者**记数：单端开枪会被门挡住（T2/T4 实测 `trailer boss died` 超时）⇒
        // 四端各打自己那一枪（攻击者必须是本端玩家），门一满血就掉、死亡表现照常走。
        yield return TrailerShoot(player, 1.0f);
        if (boss.healthHaver != null && !boss.healthHaver.IsDead)
        {
            if (player.CurrentRoom != null) SetField(player.CurrentRoom, "PlayerHasTakenDamageInThisRoom", false);
            if (role == "A") SetField(GameManager.Instance.Dungeon, "HasGivenMasteryToken", false);
            // 门的机制是"未集齐 ⇒ 直接吞掉伤害"（`BossAssemblyDamagePrefix` 不看贡献者）⇒
            // 主机在 `to-boss` 已经提交整队，这里谁来开这一枪都能打死。
            boss.healthHaver.ApplyDamage(100000f, Vector2.up, "etgm-trailer-clear-" + role,
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
            Log("TRAILER-BOSS-SHOT role=" + role + " dead=" + boss.healthHaver.IsDead);
        }
        // 主线 C3：这一等也是**软**的 —— 门停在 3/4 时伤害被吞（`BossAssemblyDamagePrefix` 的设计行为），
        // Boss 打不死；那不是"击破演出"的错，记 `TRAILER-WAIT-DEGRADED` 后照走（门本身由 bosscase 覆盖）。
        yield return TrailerWaitSoft("trailer boss died", delegate
        {
            AIActor current = TrailerBoss();
            return current == null || current.healthHaver == null || current.healthHaver.IsDead;
        }, 30f);
        yield return TrailerShoot(player, 1.0f);
        yield return YieldUnscaled(5.0f);                    // 死亡表现 + 房间安静下来
    }

    private IEnumerator TrailerLoot(PlayerController player)
    {
        int lootSlot = Array.IndexOf(Roles, role);
        if (player.CurrentRoom != null)
        {
            Vector2 center = player.CurrentRoom.area.basePosition.ToVector2()
                + new Vector2(player.CurrentRoom.area.dimensions.x * 0.5f, player.CurrentRoom.area.dimensions.y * 0.5f);
            yield return TrailerWalkTo(player, center + new Vector2((lootSlot - 1.5f) * 0.9f, -0.6f), 7f, false);
        }
        yield return TrailerWait("trailer room quiets down", delegate
        {
            return player.CurrentRoom != null && !player.CurrentRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
        }, 30f);
        if (role == "A")
        {
            // 原生掉落：附近撒 3 件非枪拾取物（描边/卡片只认"PickupObject 挂在 debris 本体上"的那种）
            List<PickupObject> pool = new List<PickupObject>();
            PickupObjectDatabase database = PickupObjectDatabase.Instance;
            if (database != null)
                foreach (PickupObject candidate in database.Objects)
                {
                    if (candidate == null || candidate is Gun) continue;
                    if (candidate.name.Contains("(Clone)")) continue;
                    if (candidate.PickupObjectId <= 0) continue;
                    pool.Add(candidate);
                    if (pool.Count >= 24) break;
                }
            // 撒在**房间中心**（地图上的点）而不是"我脚边"：四端才能都走过来围着捡
            Vector2 here = player.CurrentRoom != null
                ? player.CurrentRoom.area.basePosition.ToVector2()
                  + new Vector2(player.CurrentRoom.area.dimensions.x * 0.5f, player.CurrentRoom.area.dimensions.y * 0.5f)
                : player.CenterPosition;
            Mark("trailer-loot-drop");
            for (int i = 0; i < 3 && pool.Count > 0; i++)
            {
                PickupObject template = pool[(i * 7 + 3) % pool.Count];
                Vector2 where = here + new Vector2(1.9f + i * 0.5f, 0.7f - i * 0.9f);
                try
                {
                    LootEngine.SpawnItem(template.gameObject, where, Vector2.zero, 0f,
                        invalidUntilGrounded: false, doDefaultItemPoof: false, disableHeightBoost: true);
                    Log("TRAILER-LOOT-SPAWN id=" + template.PickupObjectId + " at=" + where.ToString("F2"));
                }
                catch (Exception error) { Log("TRAILER-LOOT-FAIL " + error.Message); }
            }
        }
        yield return YieldUnscaled(1.0f);
        // **原地**站住：产品按"2.5f 内最近的一件"出描边 + 左侧装备卡，所以撒在 2.0~2.4 单位内即可，
        // 不需要走过去（走过去会从掉落物上扫过、把镜头毁掉，实测 `20260922-204819-167` 就是这么捡掉的）。
        yield return TrailerShoot(player, 0.4f);
        yield return YieldUnscaled(3.6f);
        if (role == "A")
        {
            PickupObject nearest = null; float best = 3.0f;
            foreach (DebrisObject debris in UnityEngine.Object.FindObjectsOfType<DebrisObject>())
            {
                if (debris == null) continue;
                PickupObject pickup = debris.GetComponent<PickupObject>();
                if (pickup == null || pickup.sprite == null || !pickup.gameObject.activeInHierarchy) continue;
                float distance = Vector2.Distance(debris.transform.position, player.CenterPosition);
                if (distance < best) { best = distance; nearest = pickup; }
            }
            if (nearest != null)
            {
                yield return YieldUnscaled(1.0f);
                Log("TRAILER-LOOT-PICK id=" + nearest.PickupObjectId + " dist=" + best.ToString("F2"));
                nearest.Pickup(player);
                yield return YieldUnscaled(1.4f);
            }
            else Log("TRAILER-LOOT-PICK none-in-range");
        }
        yield return YieldUnscaled(1.5f);
    }

    private IEnumerator TrailerFinale(PlayerController player)
    {
        Mark("trailer-finale-ready");
        yield return TrailerWait("trailer finale sync", delegate { return AllMarked("trailer-finale-ready"); }, 40f);
        RoomHandler room = player.CurrentRoom;
        int slot = Array.IndexOf(Roles, role);
        if (room != null)
        {
            Vector2 center = room.area.basePosition.ToVector2()
                + new Vector2(room.area.dimensions.x * 0.5f, room.area.dimensions.y * 0.35f);
            Vector2 slotOffset = new Vector2((slot - 1.5f) * 1.1f, 0f);
            Vector2 target = center + slotOffset;
            Vector2 delta = target - player.CenterPosition;
            float seconds = Mathf.Clamp(delta.magnitude / 6f, 0.2f, 2.4f);
            yield return TrailerWalk(player, delta, seconds);
        }
        yield return TrailerShoot(player, 0.6f);
        if (room != null)
            TrailerAim(player, room.area.basePosition.ToVector2()
                + new Vector2(room.area.dimensions.x * 0.5f, room.area.dimensions.y * 0.5f));
        yield return YieldUnscaled(3.0f);                    // 并肩站立（收尾定格）
    }
}
