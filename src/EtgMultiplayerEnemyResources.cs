using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed partial class EtgMultiplayerPlugin
    {
        private const string StatueResourcePrefix = "etgm-statue:";
        private const string StatueDatabaseGuid = "3f11bbbc439c4086a180eb0fb9990cb4";

        // #93：高级枪龙。高级体不是 EnemyDatabase 条目：它是普通枪龙预制体上的公开字段
        // `DraGunController.AdvancedDraGunPrefab`（`decompiled/DraGunController.cs:29`），由原生
        // `ConvertToGold` 在战斗中 `AIActor.Spawn` 出来（同一文件 `:506`）。没有 EnemyGuid 就没有
        // 可上线的身份，主机在注册点（`EtgMultiplayerMod.cs` 的 `OnEnemyEnabled`）会直接 return，
        // 客机因此从来没有高级体复制体。这里补一条"预制体字段身份"：两端各自在本地用同一个公开
        // 字段解析出同一个预制体，不需要新协议、不改 EnemyGuid 语义。
        private const string AdvancedDragunResourcePrefix = "etgm-dragun-advanced";

        // #93：幼龙（Baby Dragun）是 `PlayerOrbitalItem.OrbitalPrefab`（`decompiled/PlayerOrbitalItem.cs:6`）
        // 上的环绕体，被原生 `BabyDragunController.BecomeEnemy` 转成敌人
        // （`decompiled/BabyDragunController.cs:205-234`）。它同样可能没有 EnemyGuid；有 itemId
        // 就足够两端解析同一个预制体。
        private const string OrbitalItemResourcePrefix = "etgm-orbital-item:";
        private static readonly Dictionary<string, AIActor> enemyPrefabsByGuid =
            new Dictionary<string, AIActor>(StringComparer.Ordinal);

        // #93 静态解析入口使用楼层级缓存；切层时释放预制体引用，保留诊断计数。
        private static AIActor advancedDragunPrefabResolved;
        private static int advancedDragunResolveAttempts;
        private static int advancedDragunResolveMisses;
        // #93 清理：v1 里顺手加过的 prefabIdentityRegistrations / prefabIdentityResolveMisses 从未被引用，
        // 会新增两条 CS0169 告警；本票不使用它们，直接删掉（告警数与 base 持平）。

        private static bool IsStatuePartName(string name)
        {
            return name == "AK47" || name == "Shotgun" || name == "Uzi" || name == "DesertEagle";
        }

        private static AIActor FindStatueResourcePart(GameObject root, string partName)
        {
            if (root == null || root.GetComponent<BossStatuesController>() == null
                || !IsStatuePartName(partName) || root.transform.childCount > 64) return null;
            AIActor found = null;
            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform child = root.transform.GetChild(i);
                if (child.name != partName) continue;
                AIActor actor = child.GetComponent<AIActor>();
                if (actor == null || child.GetComponent<BossStatueController>() == null) return null;
                if (found != null) return null;
                found = actor;
            }
            return found;
        }

        // #93：高级体判据只读原生自己的字段（`DraGunController.isAdvanced`），不看名字/坐标。
        private static bool IsAdvancedDragunActor(AIActor actor)
        {
            if (actor == null) return false;
            DraGunController controller = actor.GetComponent<DraGunController>();
            return controller != null && controller.isAdvanced;
        }

        internal static string OrbitalItemResourceIdentity(int itemId)
        {
            int wire = Instance != null && Instance.pickupWireMap != null ? Instance.pickupWireMap.ToWirePickupId(itemId) : -1;
            return wire < 0 ? null : OrbitalItemResourcePrefix + wire;
        }

        private static string EnemyResourceIdentity(AIActor actor)
        {
            if (actor == null) return null;
            // #93：高级体先于 EnemyGuid 判定。高级体的 EnemyGuid 不可依赖（原生只用公开预制体字段
            // spawn 它），两端必须走同一条本地解析路径，否则会出现"一端有该 guid 条目、另一端没有"
            // 的撕裂：主机发出定义、客机解析不到预制体。
            if (IsAdvancedDragunActor(actor)) return AdvancedDragunResourcePrefix;
            if (!string.IsNullOrEmpty(actor.EnemyGuid)) return actor.EnemyGuid;
            // Native Kill Pillars children have no EnemyGuid. Keep gameplay identity untouched.
            Transform parent = actor.transform.parent;
            if (parent == null || FindStatueResourcePart(parent.gameObject, actor.name) != actor) return null;
            return StatueResourcePrefix + actor.name;
        }

        private static void ClearEnemyResourcePrefabCache()
        {
            enemyPrefabsByGuid.Clear();
            advancedDragunPrefabResolved = null;
        }

        private static AIActor ResolveEnemyResourcePrefab(string identity)
        {
            if (string.IsNullOrEmpty(identity)) return null;
            if (!identity.StartsWith(StatueResourcePrefix, StringComparison.Ordinal))
            {
                if (identity == AdvancedDragunResourcePrefix) return ResolveAdvancedDragunPrefab();
                if (identity.StartsWith(OrbitalItemResourcePrefix, StringComparison.Ordinal))
                    return ResolveOrbitalItemPrefab(identity.Substring(OrbitalItemResourcePrefix.Length));
                AIActor prefab;
                if (enemyPrefabsByGuid.TryGetValue(identity, out prefab))
                {
                    if (prefab != null) return prefab;
                    enemyPrefabsByGuid.Remove(identity);
                }
                prefab = EnemyDatabase.GetOrLoadByGuid(identity);
                if (prefab != null) enemyPrefabsByGuid.Add(identity, prefab);
                return prefab;
            }
            string partName = identity.Substring(StatueResourcePrefix.Length);
            if (!IsStatuePartName(partName)) return null;
            AIActorDummy dummy = ResolveEnemyResourcePrefab(StatueDatabaseGuid) as AIActorDummy;
            return dummy == null ? null : FindStatueResourcePart(dummy.realPrefab, partName);
        }

        private static AIActor FindLoadedEnemyRoomClearPrefab(string identity)
        {
            if (identity == AdvancedDragunResourcePrefix) return advancedDragunPrefabResolved;
            if (identity.StartsWith(OrbitalItemResourcePrefix, StringComparison.Ordinal)) return null;
            if (identity.StartsWith(StatueResourcePrefix, StringComparison.Ordinal))
            {
                AIActorDummy dummy = FindLoadedEnemyRoomClearPrefab(StatueDatabaseGuid) as AIActorDummy;
                return dummy != null ? FindStatueResourcePart(dummy.realPrefab, identity.Substring(StatueResourcePrefix.Length)) : null;
            }
            AIActor prefab;
            if (enemyPrefabsByGuid.TryGetValue(identity, out prefab) && prefab != null) return prefab;
            EnemyDatabaseEntry entry = EnemyDatabase.HasInstance ? EnemyDatabase.GetEntry(identity) : null;
            prefab = entry == null ? null : entry.loadedPrefab as AIActor;
            if (prefab != null) enemyPrefabsByGuid[identity] = prefab;
            return prefab;
        }

        private static AIActor FindEnemyDummyRealBody(AIActorDummy dummy)
        {
            GameObject body = dummy.realPrefab;
            if (body == null) return null;
            AIActor actor = body.GetComponent<AIActor>();
            return actor != null ? actor : body.GetComponentInChildren<AIActor>(true);
        }

        // #93：高级体预制体的本地解析。①优先读场上任何普通枪龙（主机本体 / 客机复制体）的公开字段
        // `AdvancedDraGunPrefab` —— 这正是原生 spawn 高级体时用的同一个字段；复制体的组件只是被
        // 禁用（`EtgMultiplayerMod.cs` 的复制体循环 `mb.enabled = false`），序列化引用仍在。②兜底
        // 才枚举 EnemyDatabase 条目（首次会把敌人预制体全加载，只在 ① 失败时走一次）。
        private static AIActor ResolveAdvancedDragunPrefab()
        {
            if (advancedDragunPrefabResolved != null) return advancedDragunPrefabResolved;
            advancedDragunResolveAttempts++;
            try
            {
                DraGunController[] live = UnityEngine.Object.FindObjectsOfType<DraGunController>();
                for (int i = 0; i < live.Length; i++)
                {
                    DraGunController controller = live[i];
                    if (controller == null || controller.isAdvanced || controller.AdvancedDraGunPrefab == null) continue;
                    advancedDragunPrefabResolved = controller.AdvancedDraGunPrefab;
                    LogAdvancedDragunResolve("advanced dragun prefab resolved from live body " + controller.gameObject.name
                        + " (attempt " + advancedDragunResolveAttempts + ")");
                    return advancedDragunPrefabResolved;
                }
                if (EnemyDatabase.HasInstance)
                {
                    System.Collections.Generic.List<EnemyDatabaseEntry> entries = EnemyDatabase.Instance.Entries;
                    for (int i = 0; entries != null && i < entries.Count; i++)
                    {
                        AIActor prefab = null;
                        try { prefab = entries[i] == null ? null : entries[i].GetPrefab<AIActor>(); }
                        catch { prefab = null; }
                        if (prefab == null) continue;
                        DraGunController controller = prefab.GetComponent<DraGunController>();
                        if (controller == null || controller.isAdvanced || controller.AdvancedDraGunPrefab == null) continue;
                        advancedDragunPrefabResolved = controller.AdvancedDraGunPrefab;
                        LogAdvancedDragunResolve("advanced dragun prefab resolved from EnemyDatabase entry " + entries[i].name
                            + " (attempt " + advancedDragunResolveAttempts + ")");
                        return advancedDragunPrefabResolved;
                    }
                }
            }
            catch (Exception error)
            {
                LogAdvancedDragunResolve("advanced dragun prefab resolve failed: " + error.Message);
            }
            advancedDragunResolveMisses++;
            if (advancedDragunResolveMisses <= 3)
                LogAdvancedDragunResolve("advanced dragun prefab unresolved (attempt " + advancedDragunResolveAttempts
                    + " misses " + advancedDragunResolveMisses + ")");
            return null;
        }

        // #93：静态解析路径不能直接调实例方法 LogBoth。Instance 是同一个 partial class 的公开静态字段
        // （EtgMultiplayerMod.cs:916），拿到它再走原有日志出口；实例还没建就静默，不新增日志通道、
        // 不放宽原有刷屏策略（失败日志仍有 <=3 次上限）。
        private static void LogAdvancedDragunResolve(string message)
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin == null) return;
            plugin.LogBoth(message);
        }

        // #93：原生 `ConvertToGold` 先 Spawn 高级体、再 `Object.Destroy` 旧体
        // （`decompiled/DraGunController.cs:506,510`）；旧体不是战死。被替换掉的普通枪龙 id 必须走
        // 既有的静默退役通道（`CompanionAdmission.DeathFlagsSilentRetire`，`EtgMultiplayerWorld.cs`
        // 的移除 flags 构建），否则客机会把这条"无 descriptor 的移除"当成尸体去演一次死亡。
        // 只在主机注册高级体的同一拍执行；判据只认 `DraGunController.isAdvanced == false`。
        private int replacedDragunBodiesSilenced;

        private void MarkReplacedDragunBodiesSilentRetired(AIActor advanced)
        {
            if (advanced == null || IsClient) return;
            int marked = 0;
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
            {
                AIActor other = entry.Value.actor;
                if (other == null || other == advanced) continue;
                DraGunController controller = other.GetComponent<DraGunController>();
                if (controller == null || controller.isAdvanced) continue;
                if (silentRetiredEnemyIds.Contains(entry.Key)) continue;
                silentRetiredEnemyIds.Add(entry.Key);
                replacedDragunBodiesSilenced++;
                marked++;
            }
            if (marked > 0)
                LogBoth("BP93-GOLD: replaced dragun body marked silent retire ids=" + marked
                    + " (total " + replacedDragunBodiesSilenced + ")");
        }

        // #93：按 wire itemId 解析环绕体预制体（幼龙）。`PlayerOrbitalItem.OrbitalPrefab` 是
        // `PlayerOrbital` 组件，敌人本体取自它挂着的 `AIActor`（可能在该对象或其子节点上）。
        private static AIActor ResolveOrbitalItemPrefab(string itemText)
        {
            int wire;
            if (!int.TryParse(itemText, out wire) || Instance == null || Instance.pickupWireMap == null) return null;
            int itemId = Instance.pickupWireMap.FromWirePickupId(wire);
            if (itemId < 0) return null;
            PlayerOrbitalItem item = PickupObjectDatabase.GetById(itemId) as PlayerOrbitalItem;
            if (item == null || item.OrbitalPrefab == null) return null;
            GameObject root = item.OrbitalPrefab.gameObject;
            AIActor actor = root.GetComponent<AIActor>();
            if (actor == null) actor = root.GetComponentInChildren<AIActor>(true);
            return actor;
        }
    }
}
