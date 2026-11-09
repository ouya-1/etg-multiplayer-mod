// #612 挑战墙 DemonWall 双狙击手身体高度观察器。共享原生攻击不改。
//
// 原生生产者：`DemonWallChallengeModifier.Start()` 在 Boss 房里生成两具 BulletRifleMan，
// 并在这两具上写 `sprite.HeightOffGround = 7f`（`decompiled/DemonWallChallengeModifier.cs:60-61`），
// 同时在 `LateUpdate` 里逐帧 `UpdateZDepth()`。普通敌人姿态 0x10 原本不承载身体高度，
// 客机复制体的 `sprite.HeightOffGround` 会停在 prefab 自带的 0。
//
// 本驱动只读两件事：两端这具复制体的 `HeightOffGround` / `transform.position.y` / `SortOrder`，
// 以及长瞄准线的 `CustomLaserSightHeight` / `CustomLaserSightDistance` 有没有被改坏。
using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation DemonWallSniperObservation = new BossPresentationFixtureObservation();

    private const string DemonWallSniperTestId = "boss-presentation-challenge-demonwall-room";
    private const string DemonWallBossGuid = "f3b04a067a65492f8b279130323b41f0";
    // 挑战模式只在 `ChallengeManager.EnteredCombat` 里装配；Boss 房里命中 `BossChallenges`
    // 才会随机到 `DemonWallChallengeModifier`。120 s 足够等到两具 sniper 出现并稳定。
    private const float DemonWallSniperBudgetSeconds = 150f;
    private const int DemonWallSniperPollFrames = 6;

    private AIActor demonWallBoss;
    private int demonWallSniperRows;
    private int demonWallSniperLastFrame = -1;
    private string demonWallSniperLast = "-";
    private bool demonWallModifierSeen;
    private int demonWallModifierFrame = -1;
    private int demonWallSniperCount;
    private int demonWallSniperMaxCount;
    private int demonWallHostHeight7Frames;
    private int demonWallReplicaHeight7Frames;
    private int demonWallHeightRows;
    private int demonWallLayerRows;
    private int demonWallLaserRows;
    private int demonWallStateDumpFrame = -1000;
    private struct DemonWallSnapshot
    {
        public int index; public string name; public float height; public float posY; public float z;
        public int order; public bool rendererOn; public float laserH; public float laserD; public bool height7;
        // 「可见层序正确」不能只看 SortingOrder：原生深度是 `transform.position.z = y(+trimmed) - HeightOffGround`
        // （`decompiled/tk2dBaseSprite.cs:992-1024`），客机复制的 `z` 由网络插值写 transform 后再由
        // `ApplyEnemyVisibility → UpdateZDepth()` 重算。两端 `y-z` 若不等，说明输入不同。
        public bool trimmed; public int sortingLayer; public float scaleY; public int spriteId;
        public bool perp; public float boundsMinY; public string parentName;
        // #612 第三项：身体与影子的可见位（普通敌人呈现回归）。
        public bool bodyDrawn; public bool shadowOn; public bool shadowDrawn; public int shadowSid;
        public float bodyAlpha; public float shadowAlpha;
    }
    private readonly Dictionary<int, DemonWallSnapshot> demonWallSniperSeen = new Dictionary<int, DemonWallSnapshot>();
    private const int DemonWallStateDumpFrames = 300;
    // 「持续保持」这条判据不能用只印变化的行来证：读数一旦稳定就只剩首行。
    // 每 120 帧无条件印一行持续读数（两端各约 2 秒一条），窗口内密度足够、也不至于刷屏。
    private const int DemonWallSustainFrames = 120;
    private int demonWallSustainFrame = -1000;
    private int demonWallSustainRows;
    private string demonWallBossRow = "-";
    private string demonWallReplicaRow = "-";

    // #612 第2项尾句「可见层序正确」：两端 SortingLayerID / SortingOrder / renderer.enabled 与
    // z 深度公式一致（docs/current/issue612-demonwall-sniper-height-20261107.md 第七节），
    // 仍不等于屏幕上画出的前后关系一致。这里只**请求**少量关键帧截图，供后续人工/独立比图：
    // 复用共享 `CaptureProbeScreenshot`（`ScreenCapture.CaptureScreenshot`，异步取帧），
    // 不另建截图框架、不改共享泵（`BossShotsTick` / `BossShotsStop` 都不调用）。
    // 驱动不判像素、不写 PASS：请求行自带的 `pixels=request-async-unverified` 就是它的边界。
    private const int DemonWallShotMax = 4;
    // 相对「两具都稳定」的首帧：首个稳定样本（+0s）与之后的间隔点（+1s/+3s/+6s）。
    // 常量与 DemonWallShotMax 双重封顶 ⇒ 每端最多 4 张。
    private static readonly float[] DemonWallShotOffsets = new float[] { 0f, 1f, 3f, 6f };
    private bool demonWallStableSeen;
    private float demonWallStableAt = -1000f;
    private int demonWallStableFrame = -1;
    private int demonWallShotStage;
    private int demonWallShotRequests;
    private int demonWallShotErrors;

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-challenge-demonwall-room", issue = 612, bossGuid = "f3b04a067a65492f8b279130323b41f0",
            targetFloor = 4, expectedRoom = "DemonWallRoom01",
            observationSeconds = 150f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveDemonWallSnipers(room);
        },
        DemonWallSniperObservation);
        DemonWallSniperObservation.status = "INCOMPLETE(read-only-sample-only)";
        DemonWallSniperObservation.notes = "read-only bounded sample of the two challenge sniper bodies; no PASS claim; "
            + "screenshot requests are async capture requests, visible layer order stays unverified until the pngs are compared";
    }

    private void DemonWallRow(string kind, string payload)
    {
        if (kind == "sustain") demonWallSustainRows++;
        demonWallSniperRows++;
        BossFixtureLogBoth("DWROW|" + role + "|" + Time.frameCount + "|" + kind + "|" + payload);
    }

    private static string DemonWallNum(float value)
    {
        return value.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
    }

    // 挑战模式是场景输入，不是产品行为：产品 src/ 里 `_ChallengeManager` 零引用，
    // 联机路径没有任何代码打开它。客机不执行这一步。
    private void DemonWallHostOpenChallenge()
    {
        if (role != "A") return;
        if (demonWallModifierSeen) return;
        try
        {
            int before = (int)ChallengeManager.ChallengeModeType;
            if (before != (int)ChallengeModeType.ChallengeMode)
                ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode;
            int after = (int)ChallengeManager.ChallengeModeType;
            BossFixtureLogBoth("DW-MODE role=" + role + " before=" + before + " after=" + after);
        }
        catch (Exception exception)
        {
            BossFixtureLogBoth("DW-MODE-FAILED role=" + role + " " + exception.GetType().Name);
        }
    }

    // 挑战修饰器生成的两具 sniper 是 `AIActor.Spawn` 出来的 BulletRifleMan
    // （`EnemyGuid = 31a3ea0c54a745e182e22ea54844a82d`，与 `enemies_base_001` 里同名 prefab 一致）。
    //
    // 第一次实现按「父亲链上有 Boss 的 sniper1/sniper2 节点」识别 —— 那在**主机**成立，
    // 但在**客机**不成立：客机复制体是产品自己 Instantiate 出来的，没有把父物体重挂到
    // Boss 的节点上。窗口 `dw-native-2/3` 因此得到「客机 0 行」，而同一窗口的 `enemyStates`
    // 转储里明明有 `[74:31a3ea0c] [75:31a3ea0c]` 两具（`dw-native-4`）。那是量具缺陷，
    // 不是产品缺陷。改为按 guid 识别。
    //
    // DemonWall 房本身不会自然刷 BulletRifleMan（该 prefab 只在 2/3 层的
    // `Gungeon_Bat_Snipe_001` / `Mine_Joe_Guano_011` 出现，本房是 4 层 DemonWallRoom01），
    // 所以本房里出现的同 guid 敌人就是挑战修饰器生成的那两具。
    private const string DemonWallSniperGuid = "31a3ea0c54a745e182e22ea54844a82d";

    // 两个来源都看：
    //  * 主机：两具 sniper 由原生 `AIActor.Spawn` 生成，在房间 `activeEnemies` 里；
    //  * 客机：复制体由产品 `enemyStates` 建出来，不保证进房间 `activeEnemies`
    //    （窗口 `dw-native-4/5` 实测：客机 `states` 有 `[74:31a3ea0c] [75:31a3ea0c]`，
    //    但按房间列表取到 0 具）。
    // 只用 guid 过滤：本房是 4 层 `DemonWallRoom01`，BulletRifleMan 原生只在 2/3 层的
    // `Gungeon_Bat_Snipe_001` / `Mine_Joe_Guano_011` 刷，所以本房出现的同 guid 敌人
    // 就是挑战修饰器那两具。
    private List<AIActor> DemonWallSniperActors(RoomHandler room, AIActor boss)
    {
        List<AIActor> found = new List<AIActor>();
        HashSet<int> seen = new HashSet<int>();
        try
        {
            List<AIActor> all = room == null ? null : room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (all != null)
                for (int i = 0; i < all.Count; i++)
                {
                    AIActor actor = all[i];
                    if (actor == null || actor == boss) continue;
                    if (!DemonWallIsSniper(actor)) continue;
                    if (seen.Add(actor.GetInstanceID())) found.Add(actor);
                }
        }
        catch (Exception) { }
        try
        {
            System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
            if (states != null)
                foreach (System.Collections.DictionaryEntry entry in states)
                {
                    object state = entry.Value;
                    if (state == null) continue;
                    System.Reflection.FieldInfo af = state.GetType().GetField("actor");
                    AIActor actor = af == null ? null : af.GetValue(state) as AIActor;
                    if (actor == null || actor == boss) continue;
                    if (!DemonWallIsSniper(actor)) continue;
                    if (seen.Add(actor.GetInstanceID())) found.Add(actor);
                }
        }
        catch (Exception) { }
        return found;
    }

    private static bool DemonWallIsSniper(AIActor actor)
    {
        if (actor == null) return false;
        string guid = null;
        try { guid = actor.EnemyGuid; } catch (Exception) { return false; }
        return !string.IsNullOrEmpty(guid) && string.Equals(guid, DemonWallSniperGuid, StringComparison.Ordinal);
    }

    // 客机侧全量枚举：产品自己的 `enemyStates` 表里究竟有哪些敌方 id/guid。
    // 如果 sniper 不在这张表里，那就不是「我的父亲链判据漏了」，而是复制体根本没建出来。
    private void DemonWallDumpEnemyStates()
    {
        if (role == "A") return;
        try
        {
            System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
            if (states == null) { DemonWallRow("states", "table=absent"); return; }
            string line = "n=" + states.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int shown = 0;
            foreach (System.Collections.DictionaryEntry entry in states)
            {
                object state = entry.Value;
                if (state == null) continue;
                string guid = "-";
                try
                {
                    System.Reflection.FieldInfo gf = state.GetType().GetField("guid");
                    if (gf != null) guid = (string)gf.GetValue(state);
                }
                catch (Exception) { }
                line += " [" + entry.Key + ":" + (string.IsNullOrEmpty(guid) ? "-" : guid.Substring(0, Math.Min(8, guid.Length))) + "]";
                shown++;
                if (shown >= 12) { line += " ..."; break; }
            }
            DemonWallRow("states", line);
        }
        catch (Exception exception)
        {
            DemonWallRow("states", "error=" + exception.GetType().Name);
        }
    }

    private void SampleDemonWallSnipers(RoomHandler room, AIActor boss)
    {
        List<AIActor> snipers = DemonWallSniperActors(room, boss);
        demonWallSniperCount = snipers.Count;
        if (snipers.Count > demonWallSniperMaxCount) demonWallSniperMaxCount = snipers.Count;
        if (snipers.Count > 0 && !demonWallModifierSeen)
        {
            demonWallModifierSeen = true;
            demonWallModifierFrame = Time.frameCount;
            DemonWallRow("modifier", "seen=1 snipers=" + snipers.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            DemonWallDumpEnemyStates();
        }
        if (snipers.Count == 0) return;

        bool sustain = Time.frameCount - demonWallSustainFrame >= DemonWallSustainFrames;
        if (sustain) demonWallSustainFrame = Time.frameCount;
        string summary = "";
        // 「两具都稳定」= 本拍至少采到 2 具、每一具 height=7 且 renderer.enabled。只有到这一刻才请求截图，
        // 否则拍到的还是修饰器写入前 / 客机第二拍 renderer 才打开的那一帧，层序无从判读。
        int sampled = 0;
        bool stableAll = snipers.Count >= 2;
        for (int i = 0; i < snipers.Count; i++)
        {
            AIActor sniper = snipers[i];
            if (sniper == null) { stableAll = false; continue; }
            string name = sniper.transform == null ? "-" : sniper.transform.name;
            float height = -1f, posY = 0f, z = 0f;
            int sortOrder = -99999;
            bool rendererOn = false;
            try { if (sniper.sprite != null) { height = sniper.sprite.HeightOffGround; rendererOn = sniper.sprite.renderer != null && sniper.sprite.renderer.enabled; } }
            catch (Exception) { }
            try { if (sniper.transform != null) { posY = sniper.transform.position.y; z = sniper.transform.position.z; } } catch (Exception) { }
            try { if (sniper.sprite != null) sortOrder = sniper.sprite.SortingOrder; } catch (Exception) { }

            float laserHeight = -1f, laserDistance = -1f;
            try
            {
                if (sniper.aiShooter != null && sniper.aiShooter.CurrentGun != null)
                {
                    laserHeight = sniper.aiShooter.CurrentGun.CustomLaserSightHeight;
                    laserDistance = sniper.aiShooter.CurrentGun.CustomLaserSightDistance;
                }
            }
            catch (Exception) { }

            demonWallHeightRows++;
            demonWallLayerRows++;
            demonWallLaserRows++;
            if (Mathf.Abs(height - 7f) <= 0.01f)
            {
                if (role == "A") demonWallHostHeight7Frames++;
                else demonWallReplicaHeight7Frames++;
            }
            // 只在变化时打印：主机 1250+ 行同样的读数对判读没帮助（窗口 dw-native-2 就是这样）。
            bool height7 = Mathf.Abs(height - 7f) <= 0.01f;
            bool trimmed = false; int sortingLayer = -99999; float scaleY = 0f; int spriteId = -1;
            bool perp = false; float boundsMinY = 0f; string parentName = "-";
            try
            {
                if (sniper.sprite != null)
                {
                    trimmed = sniper.sprite.depthUsesTrimmedBounds;
                    sortingLayer = sniper.sprite.renderer != null ? sniper.sprite.renderer.sortingLayerID : -99999;
                    scaleY = sniper.sprite.transform.lossyScale.y;
                    spriteId = sniper.sprite.spriteId;
                    perp = sniper.sprite.IsPerpendicular;
                    // `UpdateZDepth` 的 trimmed 分支在垂直方向时把 bounds.min.y 加两次（`tk2dBaseSprite.cs:1012-1020`），
                    // 只有记下 min.y 才能把两端的 z 差值拆成「高度差」还是「trimmed/垂直标志差」。
                    boundsMinY = sniper.sprite.GetBounds().min.y;
                    parentName = sniper.transform != null && sniper.transform.parent != null
                        ? sniper.transform.parent.name : "-";
                }
            }
            catch (Exception) { }
            DemonWallSnapshot snap = new DemonWallSnapshot();
            // #612 第三项「普通敌人/影子/Boss 既有身体呈现回归」：同一拍顺带读身体与影子有没有在画。
            // 本房同时有三类载体——两具 sniper（普通敌人）、它们各自的 ShadowObject、DemonWall 本体。
            bool bodyDrawn = false, shadowOn = false, shadowDrawn = false;
            int shadowSid = -1;
            float bodyAlpha = -1f, shadowAlpha = -1f;
            try { bodyDrawn = sniper.sprite != null && sniper.sprite.renderer != null && sniper.sprite.renderer.enabled; }
            catch (Exception) { }
            try { if (sniper.sprite != null) bodyAlpha = sniper.sprite.color.a; } catch (Exception) { }
            try
            {
                if (sniper.ShadowObject != null)
                {
                    shadowOn = sniper.ShadowObject.activeInHierarchy;
                    tk2dSprite shadowSprite = sniper.ShadowObject.GetComponent<tk2dSprite>();
                    if (shadowSprite == null) shadowSprite = sniper.ShadowObject.GetComponentInChildren<tk2dSprite>(true);
                    if (shadowSprite != null)
                    {
                        shadowSid = shadowSprite.spriteId;
                        shadowDrawn = shadowSprite.renderer != null && shadowSprite.renderer.enabled;
                        // `FadeShadowCR` 只改 `color.a`，enabled 仍为 true；不读 alpha 就分不出
                        // 「影子在画」和「影子被淡到看不见」。
                        shadowAlpha = shadowSprite.color.a;
                    }
                }
            }
            catch (Exception) { }
            snap.index = i; snap.name = name; snap.height = height; snap.posY = posY; snap.z = z;
            snap.order = sortOrder; snap.rendererOn = rendererOn;
            snap.laserH = laserHeight; snap.laserD = laserDistance; snap.height7 = height7;
            snap.trimmed = trimmed; snap.sortingLayer = sortingLayer; snap.scaleY = scaleY; snap.spriteId = spriteId;
            snap.perp = perp; snap.boundsMinY = boundsMinY; snap.parentName = parentName;
            snap.bodyDrawn = bodyDrawn; snap.shadowOn = shadowOn; snap.shadowDrawn = shadowDrawn;
            snap.shadowSid = shadowSid;
            snap.bodyAlpha = bodyAlpha; snap.shadowAlpha = shadowAlpha;
            DemonWallSnapshot previous;
            bool changed = !demonWallSniperSeen.TryGetValue(i, out previous) || previous.height7 != height7
                || Mathf.Abs(previous.height - height) > 0.001f || previous.order != sortOrder
                || previous.rendererOn != rendererOn || Mathf.Abs(previous.laserH - laserHeight) > 0.001f
                || previous.bodyDrawn != bodyDrawn
                || previous.shadowDrawn != shadowDrawn || previous.shadowOn != shadowOn
                || previous.shadowSid != shadowSid;
            demonWallSniperSeen[i] = snap;
            sampled++;
            if (!height7 || !rendererOn) stableAll = false;
            if (changed || sustain)
                DemonWallRow(sustain && !changed ? "sustain" : "sniper",
                    "role=" + role + " i=" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " name=" + name
                    + " frame=" + Time.frameCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " height=" + DemonWallNum(height)
                    + " y=" + DemonWallNum(posY)
                    + " z=" + DemonWallNum(z)
                    + " yz=" + DemonWallNum(posY - z)
                    + " trimmed=" + (trimmed ? "1" : "0")
                    + " perp=" + (perp ? "1" : "0")
                    + " bminY=" + DemonWallNum(boundsMinY)
                    + " parent=" + parentName
                    + " layer=" + sortingLayer.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " scaleY=" + DemonWallNum(scaleY)
                    + " sid=" + spriteId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " order=" + sortOrder.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " renderer=" + (rendererOn ? "1" : "0")
                    + " laserH=" + DemonWallNum(laserHeight)
                    + " laserD=" + DemonWallNum(laserDistance)
                    + " body=" + (bodyDrawn ? "1" : "0")
                    // 「在位且 renderer 启用」不等于「画在画面上」：`FadeShadowCR` 把 alpha 打到 0、
                    // 或视锥/层被剔除时，这里读到的仍是 drawn。像素层序与影子可见性都还要靠截图比图。
                    // `shadowSid` 只在 prefab 影子带 `tk2dSpriteAnimator` 时才会变（本房是默认 blob 影子）。
                    + " shadow=" + (shadowOn ? (shadowDrawn ? "drawn" : "on") : "off")
                    + " shadowSid=" + shadowSid.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    // alpha 不进 changed（`FadeShadowCR` 逐帧改它，会让每帧都印）；sustain 行每 120 帧印一次。
                    + " bodyA=" + DemonWallNum(bodyAlpha)
                    + " shadowA=" + DemonWallNum(shadowAlpha));
            summary += "[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + DemonWallNum(height) + "/" + sortOrder.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]";
        }
        if (summary != demonWallSniperLast)
        {
            demonWallSniperLast = summary;
            DemonWallRow("summary", summary);
        }
        // 本拍「两具都稳定」才请求；判定与循环在同一个 Sample 里，不另设第二套计数。
        if (stableAll) DemonWallRequestShots(sampled);
    }

    // #612 第2项尾句：只**请求**关键帧截图，不判像素。共享的 `CaptureProbeScreenshot` 走
    // `ScreenCapture.CaptureScreenshot`（Unity 异步取帧），请求返回时文件通常还没落盘，
    // 因此这里写下的只是「请求时刻的读数 + 期望文件名」，不是「这一帧画出来是什么」。
    private void DemonWallRequestShots(int sniperCount)
    {
        if (!demonWallStableSeen)
        {
            demonWallStableSeen = true;
            demonWallStableAt = Time.realtimeSinceStartup;
            demonWallStableFrame = Time.frameCount;
            DemonWallRow("stable", "frame=" + Time.frameCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " snipers=" + sniperCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " height7=1 renderer=1");
        }
        if (demonWallShotStage >= DemonWallShotOffsets.Length || demonWallShotRequests >= DemonWallShotMax) return;
        float elapsed = Time.realtimeSinceStartup - demonWallStableAt;
        float offset = DemonWallShotOffsets[demonWallShotStage];
        if (elapsed < offset) return;
        demonWallShotStage++;
        demonWallShotRequests++;
        string name = "dw612-" + role + "-f" + Time.frameCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "-s" + demonWallShotStage.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png";
        try
        {
            string directory = System.IO.Path.Combine(output, "screenshots");
            System.IO.Directory.CreateDirectory(directory);
            CaptureProbeScreenshot(System.IO.Path.Combine(directory, name));
        }
        catch (Exception exception)
        {
            demonWallShotErrors++;
            BossFixtureLogBoth("DW-SHOT-ERROR role=" + role
                + " frame=" + Time.frameCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " name=" + name
                + " error=" + exception.GetType().Name + ":" + exception.Message);
            return;
        }
        // `demonWallSniperSeen[i]` 在本拍已写入刚采到的快照，所以请求行与同拍读数同源。
        for (int i = 0; i < sniperCount; i++)
        {
            DemonWallSnapshot snap;
            if (!demonWallSniperSeen.TryGetValue(i, out snap)) continue;
            DemonWallRow("shot",
                "i=" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " frame=" + Time.frameCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " png=" + name
                + " stage=" + demonWallShotStage.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " offset=" + offset.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " elapsed=" + elapsed.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " height=" + DemonWallNum(snap.height)
                + " yz=" + DemonWallNum(snap.posY - snap.z)
                + " order=" + snap.order.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " layer=" + snap.sortingLayer.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " trimmed=" + (snap.trimmed ? "1" : "0")
                + " perp=" + (snap.perp ? "1" : "0")
                + " renderer=" + (snap.rendererOn ? "1" : "0")
                + " scaleY=" + DemonWallNum(snap.scaleY)
                + " sid=" + snap.spriteId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " laserH=" + DemonWallNum(snap.laserH)
                + " laserD=" + DemonWallNum(snap.laserD)
                + " pixels=request-async-unverified");
        }
    }

    private IEnumerator ObserveDemonWallSnipers(RoomHandler room)
    {
        BossFixtureLogBoth(DemonWallSniperTestId + " observer start role=" + role
            + " readOnly=1 boundedSeconds=" + DemonWallSniperBudgetSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
        float deadline = Time.realtimeSinceStartup + DemonWallSniperBudgetSeconds;
        DemonWallHostOpenChallenge();
        while (Time.realtimeSinceStartup < deadline)
        {
            try
            {
                if (demonWallBoss == null) demonWallBoss = BossFixtureFindBoss(room);
                if (demonWallBoss != null && Time.frameCount - demonWallSniperLastFrame >= DemonWallSniperPollFrames)
                {
                    demonWallSniperLastFrame = Time.frameCount;
                    SampleDemonWallSnipers(room, demonWallBoss);
                }
                // 客机侧无条件周期枚举：即使没找到 sniper，也要留下「表里有哪些敌人」这条读数。
                if (role != "A" && demonWallBoss != null
                    && Time.frameCount - demonWallStateDumpFrame >= DemonWallStateDumpFrames)
                {
                    demonWallStateDumpFrame = Time.frameCount;
                    DemonWallDumpEnemyStates();
                }
            }
            catch (Exception exception)
            {
                BossFixtureLogBoth("DW-ERROR role=" + role + " " + exception.GetType().Name + " " + exception.Message);
            }
            yield return null;
        }
        BossFixtureLogBoth("DW-SUMMARY role=" + role
            + " modifierSeen=" + (demonWallModifierSeen ? "1" : "0")
            + " modifierFrame=" + demonWallModifierFrame.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " snipers=" + demonWallSniperCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " maxSnipers=" + demonWallSniperMaxCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " hostHeight7=" + demonWallHostHeight7Frames.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " replicaHeight7=" + demonWallReplicaHeight7Frames.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " heightRows=" + demonWallHeightRows.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " layerRows=" + demonWallLayerRows.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " laserRows=" + demonWallLaserRows.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " sustainRows=" + demonWallSustainRows.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " shotRequests=" + demonWallShotRequests.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " shotErrors=" + demonWallShotErrors.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " stableFrame=" + demonWallStableFrame.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " pixels=request-async-unverified"
            + " bossRow=" + demonWallBossRow);
        DemonWallSniperObservation.N1 = "observed(room=" + (room == null ? "-" : room.GetRoomName()) + ")";
        DemonWallSniperObservation.N2 = demonWallModifierSeen
            ? "observed(snipers=" + demonWallSniperMaxCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")"
            : "absent(no challenge modifier in this window)";
        DemonWallSniperObservation.status = "INCOMPLETE(read-only-sample-only)";
    }
}
