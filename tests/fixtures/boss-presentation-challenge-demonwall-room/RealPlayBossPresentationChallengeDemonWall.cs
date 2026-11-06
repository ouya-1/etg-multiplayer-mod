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
        public int index; public string name; public float height; public float posY;
        public int order; public bool rendererOn; public float laserH; public float laserD; public bool height7;
    }
    private readonly Dictionary<int, DemonWallSnapshot> demonWallSniperSeen = new Dictionary<int, DemonWallSnapshot>();
    private const int DemonWallStateDumpFrames = 300;
    private string demonWallBossRow = "-";
    private string demonWallReplicaRow = "-";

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
        DemonWallSniperObservation.notes = "read-only bounded sample of the two challenge sniper bodies; no PASS claim";
    }

    private void DemonWallRow(string kind, string payload)
    {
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

        string summary = "";
        for (int i = 0; i < snipers.Count; i++)
        {
            AIActor sniper = snipers[i];
            if (sniper == null) continue;
            string name = sniper.transform == null ? "-" : sniper.transform.name;
            float height = -1f, posY = 0f;
            int sortOrder = -99999;
            bool rendererOn = false;
            try { if (sniper.sprite != null) { height = sniper.sprite.HeightOffGround; rendererOn = sniper.sprite.renderer != null && sniper.sprite.renderer.enabled; } }
            catch (Exception) { }
            try { if (sniper.transform != null) posY = sniper.transform.position.y; } catch (Exception) { }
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
            DemonWallSnapshot snap = new DemonWallSnapshot();
            snap.index = i; snap.name = name; snap.height = height; snap.posY = posY;
            snap.order = sortOrder; snap.rendererOn = rendererOn;
            snap.laserH = laserHeight; snap.laserD = laserDistance; snap.height7 = height7;
            DemonWallSnapshot previous;
            bool changed = !demonWallSniperSeen.TryGetValue(i, out previous) || previous.height7 != height7
                || Mathf.Abs(previous.height - height) > 0.001f || previous.order != sortOrder
                || previous.rendererOn != rendererOn || Mathf.Abs(previous.laserH - laserHeight) > 0.001f;
            demonWallSniperSeen[i] = snap;
            if (changed)
                DemonWallRow("sniper", "role=" + role + " i=" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " name=" + name
                    + " height=" + DemonWallNum(height)
                    + " y=" + DemonWallNum(posY)
                    + " order=" + sortOrder.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " renderer=" + (rendererOn ? "1" : "0")
                    + " laserH=" + DemonWallNum(laserHeight)
                    + " laserD=" + DemonWallNum(laserDistance));
            summary += "[" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + DemonWallNum(height) + "/" + sortOrder.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]";
        }
        if (summary != demonWallSniperLast)
        {
            demonWallSniperLast = summary;
            DemonWallRow("summary", summary);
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
            + " bossRow=" + demonWallBossRow);
        DemonWallSniperObservation.N1 = "observed(room=" + (room == null ? "-" : room.GetRoomName()) + ")";
        DemonWallSniperObservation.N2 = demonWallModifierSeen
            ? "observed(snipers=" + demonWallSniperMaxCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")"
            : "absent(no challenge modifier in this window)";
        DemonWallSniperObservation.status = "INCOMPLETE(read-only-sample-only)";
    }
}
