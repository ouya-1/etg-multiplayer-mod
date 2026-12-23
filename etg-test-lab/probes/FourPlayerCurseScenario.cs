using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

// P5-3 遗留①（定向夹具，按用户要求自建）：**A 拾取一枚诅咒物品 → A 自己的 `StatType.Curse` 上升，
// 且 B/C/D 不受污染**。这条夹具不 mock 任何被测代码：
//   * 物品是真的被动道具（`PickupObjectDatabase` 里的第一个可用 `PassiveItem`）；
//   * "诅咒"用的是**游戏自己的** `CursedItemModifier`（它 `Start()` 时给
//     `passiveStatModifiers` 追加 `StatType.Curse +1` ADDITIVE，见 `decompiled/CursedItemModifier.cs:11-24`）；
//   * 拾取走**原生拾取路径**（`LootEngine.GivePrefabToPlayer` → `Pickup` → `stats.RecalculateStats`），
//     因此这条链上被验证的是 `P5-4`（重算=离散事件）与 `P5-1`（Curse 上行的每槽位权威表）。
// 断言两侧都读**产品自己的**账：
//   * 主机侧每槽位权威表 `curseBySlot`（`src/EtgMultiplayerVitals.cs:449-458`）；
//   * 各端本地 `player.stats.GetStatValue(StatType.Curse)`。
public sealed partial class FourPlayerScenario
{
    private IEnumerator RunCurseScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");

        int mySlot = Field<byte>("mySlot");
        Dictionary<int, byte> curseBefore = SnapshotCurseBySlot();
        float localCurseBefore = player.stats.GetStatValue(PlayerStats.StatType.Curse);
        int itemsBefore = player.passiveItems != null ? player.passiveItems.Count : 0;

        string grantedFile = Path.Combine(root, "curse-granted-" + role + ".ok");
        // 队友等的是 **A 的**标记文件（首次实测 `20260920-000857-708`：这里写成了各自的
        // `curse-granted-<role>.ok`，而只有 A 会写自己的那份 ⇒ B/C/D 全部超时）。
        string hostGrantedFile = Path.Combine(root, "curse-granted-A.ok");
        string observedFile = Path.Combine(root, "curse-observed-" + role + ".ok");
        if (File.Exists(grantedFile)) File.Delete(grantedFile);
        if (File.Exists(observedFile)) File.Delete(observedFile);

        // 只有 A（主机）拿物品：这样"污染他人"的失败模式才有唯一归因。
        if (role == "A")
        {
            PickupObject prefab = FindCursedPassiveItem();
            bool needsModifier = prefab == null;
            if (needsModifier) prefab = FindPlainPassiveItem();
            Check(prefab != null, "the curse fixture resolves a real passive item prefab");
            if (prefab == null) yield break;
            GameObject clone = UnityEngine.Object.Instantiate(prefab.gameObject);
            clone.name = prefab.name + "(Cloned)";
            if (needsModifier)
            {
                // 游戏自己的诅咒组件（`CursedItemModifier` 在 `Start()` 里把 `StatType.Curse +1` ADDITIVE
                // 追加进 `passiveStatModifiers`，见 `decompiled/CursedItemModifier.cs:11-24`）。
                // **必须先激活并让 `Start()` 真的跑过**再交给玩家：首次实测（`20260920-000736-382`）
                // 就是先在未激活的克隆体上挂组件、同一帧就 `GivePrefabToPlayer`，于是 `Start()` 没跑、
                // 修饰符没入数组，A 的 Curse 停在 0（夹具如实报了 FAIL）。
                clone.SetActive(false);
                clone.AddComponent<CursedItemModifier>();
                clone.SetActive(true);
                yield return null;      // 让 `Start()` 在这一帧之后执行
            }
            LootEngine.GivePrefabToPlayer(clone, player);
            Log("CURSE-GRANT role=A item=" + prefab.name + " id="
                + PickupObjectDatabase.GetId(prefab).ToString(CultureInfo.InvariantCulture)
                + (needsModifier ? " cursedByModifier" : " nativelyCursed"));
            File.WriteAllText(grantedFile, "granted");
        }

        yield return WaitFor("the cursed item is granted on the host", delegate
        {
            if (role != "A") return File.Exists(hostGrantedFile);
            return player.passiveItems != null && player.passiveItems.Count > itemsBefore;
        }, 20f);
        if (failed) yield break;

        // 上报是"重算触发 + 0.2s 周期"两条路径，给一个完整往返窗口。
        yield return YieldUnscaled(4f);

        float localCurseAfter = player.stats.GetStatValue(PlayerStats.StatType.Curse);
        Dictionary<int, byte> curseAfter = SnapshotCurseBySlot();
        int itemsAfter = player.passiveItems != null ? player.passiveItems.Count : 0;

        if (role == "A")
        {
            byte aBefore = SlotCurse(curseBefore, mySlot);
            byte aAfter = SlotCurse(curseAfter, mySlot);
            Check(aAfter == aBefore + 1,
                "the host's per-slot curse table for the picker rose by exactly 1 ("
                    + aBefore + " -> " + aAfter + ")");
            Check(localCurseAfter == localCurseBefore + 1f,
                "the picker's own StatType.Curse rose by exactly 1 ("
                    + localCurseBefore.ToString("0", CultureInfo.InvariantCulture) + " -> "
                    + localCurseAfter.ToString("0", CultureInfo.InvariantCulture) + ")");
            // 其余三名队友的权威值必须一动不动。
            for (byte slot = 1; slot <= 3; slot++)
            {
                byte before = SlotCurse(curseBefore, slot);
                byte after = SlotCurse(curseAfter, slot);
                Check(after == before, "teammate slot " + slot + " curse unchanged in the host table ("
                    + before + " -> " + after + ")");
            }
            Log("CURSE-HOST table=" + DescribeCurse(curseAfter) + " local="
                + localCurseAfter.ToString("0", CultureInfo.InvariantCulture));
        }
        else
        {
            // 队友既没有拿到物品，本地 Curse 也不该动。
            Check(itemsAfter == itemsBefore,
                "the client did not receive the item (passives " + itemsBefore + " -> " + itemsAfter + ")");
            Check(Mathf.Abs(localCurseAfter - localCurseBefore) < 0.001f,
                "the client's own StatType.Curse did not change ("
                    + localCurseBefore.ToString("0", CultureInfo.InvariantCulture) + " -> "
                    + localCurseAfter.ToString("0", CultureInfo.InvariantCulture) + ")");
            Log("CURSE-CLIENT role=" + role + " local="
                + localCurseAfter.ToString("0", CultureInfo.InvariantCulture));
        }

        File.WriteAllText(observedFile, "observed");
        yield return WaitFor("every process observed the outcome", delegate
        {
            foreach (string r in new string[] { "A", "B", "C", "D" })
                if (!File.Exists(Path.Combine(root, "curse-observed-" + r + ".ok"))) return false;
            return true;
        }, 25f);
        if (!failed)
            Log("CURSE-DONE role=" + role + " slot=" + mySlot);

        // P5-5 遗留②（第 27 轮续的定向夹具）：`-etgm-lotj 1` 时才跑，默认不影响本场景既有判定。
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-lotj") == "1")
            yield return RunLordOfTheJammedStage();
    }

    // --------------------------------------------------------------------------------------------
    // P5-5 遗留②：**Lord of the Jammed 可自动化的核心语义** —— "四人 Curse 均值 ≥10 ⇒ 主机裁决
    // ⇒ 四端各自物化原生 Curse Reaper，且 6 秒后仍在本端（不被本地杀掉/销毁）"。
    // 不 mock 被测代码：
    //   * 诅咒走**原生** `PlayerStats.SetBaseStatValue(StatType.Curse, 10)` + 原生 `RecalculateStats`
    //     （产品的 P5-4 重算事件正是挂在重算路径上，产品自己的 vitals 上报再把它送到主机的
    //     `curseBySlot` ⇒ 均值 ≥10）；
    //   * 裁决与物化全走产品自己的 `LOTJ-DECIDE` → `Dungeon.SpawnCurseReaper()` → 状态广播 → 客户端重放；
    //   * 断言读**各端自己的原生** `Dungeon.CurseReaperActive`（实体真的在**这一端**）与产品自己的
    //     私有账（`lotjDecisions` / `lotjHostSummons` / `lotjMirrorPresent`，与 `curseBySlot` 同一种反射读法）。
    // 未覆盖（如实声明）：跨房间/跨层追击与"传送后追赶途中不攻击"需要移动/换层的长窗口，本阶段不测。
    private IEnumerator RunLordOfTheJammedStage()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        try
        {
            player.stats.SetBaseStatValue(PlayerStats.StatType.Curse, 10f, player);
            player.stats.RecalculateStats(player, true, true);
        }
        catch (Exception e) { Log("LOTJ-SETUP failed role=" + role + ": " + e.Message); }
        Log("LOTJ-SETUP role=" + role + " curse="
            + player.stats.GetStatValue(PlayerStats.StatType.Curse).ToString("0", CultureInfo.InvariantCulture));

        yield return WaitFor("every end materialises the native curse reaper (CurseReaperActive)", delegate
        {
            Dungeon dungeon = GameManager.Instance != null ? GameManager.Instance.Dungeon : null;
            return dungeon != null && dungeon.CurseReaperActive;
        }, 30f);

        Dungeon here = GameManager.Instance != null ? GameManager.Instance.Dungeon : null;
        bool present = here != null && here.CurseReaperActive;
        Check(present, "this end materialised the native curse reaper (CurseReaperActive=" + (present ? 1 : 0) + ")");
        if (role == "A")
        {
            uint decisions = Field<uint>("lotjDecisions");
            Check(decisions > 0, "the host judged the summon itself (lotjDecisions=" + decisions + " > 0)");
            Log("LOTJ-HOST decisions=" + decisions + " summons=" + Field<long>("lotjHostSummons")
                + " deniedByMean=" + Field<long>("lotjDeniedByMean"));
        }
        else
        {
            bool mirror = Field<bool>("lotjMirrorPresent");
            Check(mirror, "the client replayed the host's presence decision (lotjMirrorPresent=" + (mirror ? 1 : 0) + ")");
            Log("LOTJ-CLIENT role=" + role + " mirror=" + (mirror ? 1 : 0)
                + " replaySpawns=" + Field<long>("lotjReplaySpawns"));
        }

        // 不被本地杀掉/销毁：再过 6 秒仍在本端（任何一端把这一只杀掉都会让这条红）。
        float until = Time.unscaledTime + 6f;
        while (Time.unscaledTime < until) yield return null;
        Dungeon later = GameManager.Instance != null ? GameManager.Instance.Dungeon : null;
        bool still = later != null && later.CurseReaperActive;
        Check(still, "the curse reaper is still present on this end 6s later (it is not killed or despawned locally)");

        string doneFile = Path.Combine(root, "lotj-done-" + role + ".ok");
        if (File.Exists(doneFile)) File.Delete(doneFile);
        File.WriteAllText(doneFile, "done");
        yield return WaitFor("every process finished the LotJ stage", delegate
        {
            foreach (string r in new string[] { "A", "B", "C", "D" })
                if (!File.Exists(Path.Combine(root, "lotj-done-" + r + ".ok"))) return false;
            return true;
        }, 25f);
        if (!failed) Log("LOTJ-DONE role=" + role + " slot=" + Field<byte>("mySlot"));
        if (failed) yield break;

        // ---- P5-19②：LotJ 镰刀弹幕纳入敌人弹丸通道（用户裁定 2026-09-22） ------------------
        // 本场景的落脚层（`RunFoyerScenario` 收在 floor1 CASTLEGEON、四人钉在入口编队）没有
        // 炮塔类无主 bank：`CartTurretController` 是矿井族、`SimpleTurretController` 在发售资源集里
        // 没有任何 prefab（T10 取证 `bundles=30/30 assets=4207` 全否决）、普通敌人走的是
        // `EnemyBankProjectileCreated` 的敌人分支（`TryFindEnemyActor` 登记，不碰
        // `hostTrapShots`）⇒ 该计数的任何增量都只能来自 LotJ 的 `GrimReaperSwing1`
        // （每拍 12 发，`decompiled/GrimReaperSwing1.cs` `NumBullets=12`，`ShootTimer=3s`）。
        // 主机：等到完整一拍（+12，postfix → `IsLotJBank` 短路 → `TrapOwnerFamily` 登记广播）。
        // 客户端：等到主机那一拍被重放进本端（`clientTrapReplicas` +1 = 捕获→广播→指纹索引解析
        // →Spawn 全链），且解析零 miss（= `EnsureTrapBulletIndex` 放行 LotJ bank 的那条改动
        // 真的生效）。抑制计数按 fail-open 设计**只记录不断言**：0.8s 权威窗对 3s 开火节奏是
        // 概率对齐（错拍放行本端那一份是设计内行为），硬判会 flaky。
        long shotsBefore = Field<long>("hostTrapShots");
        long replicasBefore = Field<long>("clientTrapReplicas");
        Log("LOTJ-BULLETS-START role=" + role + " hostShots=" + shotsBefore
            + " replicas=" + replicasBefore + " misses=" + Field<long>("trapBulletIndexMisses"));
        if (role == "A")
        {
            yield return WaitFor("the host authors a full twelve-way LotJ volley through the bank capture path",
                delegate { return Field<long>("hostTrapShots") >= shotsBefore + 12; }, 30f);
            long shots = Field<long>("hostTrapShots");
            Check(shots >= shotsBefore + 12,
                "the host authored at least one full LotJ volley through the capture path (hostTrapShots "
                    + shotsBefore + " -> " + shots + ")");
        }
        else
        {
            yield return WaitFor("the host's LotJ volley is replayed on this end",
                delegate { return Field<long>("clientTrapReplicas") >= replicasBefore + 1; }, 30f);
            yield return YieldUnscaled(2f);
            long replicas = Field<long>("clientTrapReplicas");
            long misses = Field<long>("trapBulletIndexMisses");
            Check(replicas >= replicasBefore + 1,
                "the host's LotJ volley spawned as network replicas on this end (clientTrapReplicas "
                    + replicasBefore + " -> " + replicas + ")");
            Check(misses == 0,
                "every LotJ replica resolved through the fingerprint index (trapBulletIndexMisses="
                    + misses + ")");
        }
        Log("LOTJ-BULLETS role=" + role + " hostShots=" + Field<long>("hostTrapShots")
            + " replicas=" + Field<long>("clientTrapReplicas")
            + " suppressed=" + Field<long>("clientTrapSuppressed")
            + " skipped=" + Field<long>("clientTrapSuppressSkipped")
            + " misses=" + Field<long>("trapBulletIndexMisses"));
        Mark("lotj-bullets");
        yield return WaitFor("every process finished the LotJ bullet stage",
            delegate { return AllMarked("lotj-bullets"); }, 30f);
        if (!failed) Log("LOTJ-BULLETS-DONE role=" + role);
    }

    // 优先：**原生就带 Curse** 的被动道具（最忠实的"诅咒物品"，不需要我们挂任何组件）。
    private static PickupObject FindCursedPassiveItem()
    {
        if (!PickupObjectDatabase.HasInstance) return null;
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            PickupObject candidate = objects[i];
            if (candidate == null || !(candidate is PassiveItem)) continue;
            if (candidate.quality == PickupObject.ItemQuality.EXCLUDED) continue;
            PassiveItem passive = (PassiveItem)candidate;
            if (passive.passiveStatModifiers == null) continue;
            for (int m = 0; m < passive.passiveStatModifiers.Length; m++)
                if (passive.passiveStatModifiers[m].statToBoost == PlayerStats.StatType.Curse
                    && passive.passiveStatModifiers[m].amount > 0f)
                    return candidate;
        }
        return null;
    }

    // 第一个"干净"的被动道具：不自身带 Curse 修饰符，也不带诅咒组件 —— 这样 A 的 Curse 变化
    // 只可能来自我们挂上去的 `CursedItemModifier`，断言才有唯一归因。
    private static PickupObject FindPlainPassiveItem()
    {
        if (!PickupObjectDatabase.HasInstance) return null;
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            PickupObject candidate = objects[i];
            if (candidate == null || !(candidate is PassiveItem)) continue;
            if (candidate.quality == PickupObject.ItemQuality.EXCLUDED) continue;
            if (candidate.GetComponent<CursedItemModifier>() != null) continue;
            PassiveItem passive = (PassiveItem)candidate;
            bool carriesCurse = false;
            if (passive.passiveStatModifiers != null)
                for (int m = 0; m < passive.passiveStatModifiers.Length; m++)
                    if (passive.passiveStatModifiers[m].statToBoost == PlayerStats.StatType.Curse)
                        carriesCurse = true;
            if (carriesCurse) continue;
            return candidate;
        }
        return null;
    }

    private Dictionary<int, byte> SnapshotCurseBySlot()
    {
        Dictionary<int, byte> live = Field<Dictionary<int, byte>>("curseBySlot");
        Dictionary<int, byte> copy = new Dictionary<int, byte>();
        if (live == null) return copy;
        foreach (KeyValuePair<int, byte> pair in live) copy[pair.Key] = pair.Value;
        return copy;
    }

    private static byte SlotCurse(Dictionary<int, byte> table, int slot)
    {
        byte value;
        return table != null && table.TryGetValue(slot, out value) ? value : (byte)0;
    }

    private static string DescribeCurse(Dictionary<int, byte> table)
    {
        if (table == null || table.Count == 0) return "(empty)";
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        List<int> slots = new List<int>(table.Keys);
        slots.Sort();
        for (int i = 0; i < slots.Count; i++)
        {
            if (i > 0) text.Append(',');
            text.Append('s').Append(slots[i]).Append('=').Append(table[slots[i]]);
        }
        return text.ToString();
    }
}
