using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

// V-4 遗留①的定向夹具（按用户要求自建）：**霸权币（HC）被客户端拾取后，四端的世界实体都要消失**，
// 且只有拾取者本机的 `META_CURRENCY` 账目变化（`D32`：元进度各机独立）。
// 不 mock 被测代码：
//   * 拾取物是道具库里**真实的** `CurrencyPickup`（`IsMetaCurrency == true`）；
//   * 出生走 `LootEngine.SpawnItem`（正是本 mod 的世界生成观察点 `WorldLootSpawnPostfix`），
//     因此主机会把它登记成网络化拾取物并复制给四端 —— 与原生掉落同一条路；
//   * 拾取走**原生碰撞**（`CurrencyPickup.Pickup` → `GameStatsManager.RegisterStatChange(META_CURRENCY)`）。
public sealed partial class FourPlayerScenario
{
    private const float MetaPickupRadius = 6f;

    private IEnumerator RunMetaScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");

        int mySlot = Field<byte>("mySlot");
        string seenFile = Path.Combine(root, "meta-seen-" + role + ".ok");
        string goneFile = Path.Combine(root, "meta-gone-" + role + ".ok");
        string positionFile = Path.Combine(root, "meta-position.tsv");
        string collectedFile = Path.Combine(root, "meta-collected.ok");
        if (File.Exists(seenFile)) File.Delete(seenFile);
        if (File.Exists(goneFile)) File.Delete(goneFile);
        if (role == "A" && File.Exists(collectedFile)) File.Delete(collectedFile);
        if (role == "A" && File.Exists(positionFile)) File.Delete(positionFile);

        float creditsBefore = GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.META_CURRENCY);

        // 主机在离 B 约 4 单位处放一枚真实的霸权币。
        if (role == "A")
        {
            CurrencyPickup prefab = FindMetaCurrencyPrefab();
            Check(prefab != null, "the meta fixture resolves a real IsMetaCurrency CurrencyPickup prefab");
            if (prefab == null) yield break;
            RoomHandler room = player.CurrentRoom;
            // 离 A **4 单位**：拾取是碰撞触发的，4 单位足够让 A 不会顺手碰掉它（B 要走过来）。
            IntVector2? cell = room != null
                ? room.GetNearestAvailableCell(player.CenterPosition + new Vector2(4f, 0f), IntVector2.One, CellTypes.FLOOR)
                : (IntVector2?)null;
            Check(cell.HasValue, "the meta fixture finds a spawn cell");
            if (!cell.HasValue) yield break;
            Vector2 spawn = cell.Value.ToVector2() + new Vector2(0.5f, 0.5f);
            LootEngine.SpawnItem(prefab.gameObject, spawn, Vector2.zero, 0.6f);
            File.WriteAllText(positionFile,
                spawn.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + spawn.y.ToString("R", CultureInfo.InvariantCulture));
            Log("META-SPAWN at " + spawn.x.ToString("0.0", CultureInfo.InvariantCulture) + ","
                + spawn.y.ToString("0.0", CultureInfo.InvariantCulture));
        }

        yield return WaitFor("the meta position exists", delegate
        { return File.Exists(positionFile); }, 20f);
        if (failed) yield break;
        string[] fields = File.ReadAllText(positionFile).Split('\t');
        Vector2 position = new Vector2(
            float.Parse(fields[0], CultureInfo.InvariantCulture),
            float.Parse(fields[1], CultureInfo.InvariantCulture));

        // 四端都要先看到这枚币（实体复制）。
        yield return WaitFor("the meta pickup appears on this process", delegate
        { return CountMetaNear(position, MetaPickupRadius) > 0; }, 25f);
        if (failed) yield break;
        int seen = CountMetaNear(position, MetaPickupRadius);
        Check(seen > 0, "this process sees the meta pickup in the world (count=" + seen + ")");
        File.WriteAllText(seenFile, "seen");
        Log("META-SEEN role=" + role + " count=" + seen);

        // B（客户端）真的走过去捡：原生碰撞 → 本机档案 +credit → 上行 claim → 主机撤实体。
        if (role == "B")
        {
            yield return WaitFor("all four processes saw the meta pickup", delegate
            {
                foreach (string r in new string[] { "A", "B", "C", "D" })
                    if (!File.Exists(Path.Combine(root, "meta-seen-" + r + ".ok"))) return false;
                return true;
            }, 25f);
            if (failed) yield break;
            for (int leg = 0; leg < 10; leg++)
            {
                Vector2 target;
                if (!NearestMeta(position, MetaPickupRadius + 2f, out target)) break;
                player.ForceMoveToPoint(target, 0f, 1f);
                yield return YieldUnscaled(0.8f);
                if (CountMetaNear(position, MetaPickupRadius) == 0) break;
            }
            File.WriteAllText(collectedFile, "collected");
            Log("META-COLLECTED role=B");
        }

        yield return WaitFor("the collector finished", delegate
        { return File.Exists(collectedFile); }, 25f);
        if (failed) yield break;

        // 关键断言：**四端**的世界实体都要消失。
        yield return WaitFor("the meta pickup disappears on this process", delegate
        { return CountMetaNear(position, MetaPickupRadius) == 0; }, 25f);
        if (failed) yield break;
        Check(CountMetaNear(position, MetaPickupRadius) == 0,
            "the meta pickup entity is gone on this process");
        File.WriteAllText(goneFile, "gone");

        float creditsAfter = GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.META_CURRENCY);
        if (role == "B")
        {
            Check(creditsAfter > creditsBefore,
                "the collector's own META_CURRENCY rose (" + creditsBefore.ToString("0", CultureInfo.InvariantCulture)
                    + " -> " + creditsAfter.ToString("0", CultureInfo.InvariantCulture) + ")");
        }
        else
        {
            Check(Mathf.Abs(creditsAfter - creditsBefore) < 0.5f,
                "a non-collector's META_CURRENCY did not change ("
                    + creditsBefore.ToString("0", CultureInfo.InvariantCulture) + " -> "
                    + creditsAfter.ToString("0", CultureInfo.InvariantCulture) + ")");
        }
        Log("META-DONE role=" + role + " slot=" + mySlot + " credits="
            + creditsAfter.ToString("0", CultureInfo.InvariantCulture));

        yield return WaitFor("every process saw the entity disappear", delegate
        {
            foreach (string r in new string[] { "A", "B", "C", "D" })
                if (!File.Exists(Path.Combine(root, "meta-gone-" + r + ".ok"))) return false;
            return true;
        }, 25f);
    }

    // 道具库里的第一枚 `IsMetaCurrency` 拾取物（霸权币）——名字不做假设，只看字段。
    private static CurrencyPickup FindMetaCurrencyPrefab()
    {
        if (!PickupObjectDatabase.HasInstance) return null;
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            CurrencyPickup pickup = objects[i] as CurrencyPickup;
            if (pickup != null && pickup.IsMetaCurrency) return pickup;
        }
        return null;
    }

    private static int CountMetaNear(Vector2 center, float radius)
    {
        int count = 0;
        CurrencyPickup[] pickups = UnityEngine.Object.FindObjectsOfType<CurrencyPickup>();
        for (int i = 0; i < pickups.Length; i++)
        {
            CurrencyPickup pickup = pickups[i];
            if (pickup == null || !pickup.IsMetaCurrency || pickup.gameObject == null) continue;
            if (!pickup.gameObject.activeInHierarchy) continue;
            if (Vector2.Distance(pickup.transform.position, center) <= radius) count++;
        }
        return count;
    }

    private static bool NearestMeta(Vector2 center, float radius, out Vector2 target)
    {
        target = Vector2.zero;
        float best = radius;
        bool found = false;
        CurrencyPickup[] pickups = UnityEngine.Object.FindObjectsOfType<CurrencyPickup>();
        for (int i = 0; i < pickups.Length; i++)
        {
            CurrencyPickup pickup = pickups[i];
            if (pickup == null || !pickup.IsMetaCurrency || pickup.gameObject == null) continue;
            if (!pickup.gameObject.activeInHierarchy) continue;
            float distance = Vector2.Distance(pickup.transform.position, center);
            if (distance > best) continue;
            best = distance;
            target = pickup.transform.position;
            found = true;
        }
        return found;
    }
}
