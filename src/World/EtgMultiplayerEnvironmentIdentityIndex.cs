using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {

        // 本次修复的入口：**冻结身份优先**。`EnvironmentId` 的哈希把**调用时刻的坐标**盖进去，所以一口
        // 被 destabilize 的锅漂移之后重算出来的 id 就变了 ——
        //   · 索引里那条被 `IsLiveEnvironmentTarget` 判 stale 剔除（`:1799-1804`）；
        //   · 列表线性查的 `EnvironmentId(item) == id` 必然失配（重算的是**新位置**的哈希）；
        //   · 只剩"同类型最近活体、半径 3f"的兜底（`:1969-1977`），而主机端 3 单位内可能没有活体
        //     —— 第 18 轮 `ENV-RESOLVE` A 端 `found=0` / `nearestUnits=none` 就是这个形状。
        // 这里改成读**首次登记时冻结**的 id（见 `FreezeEnvironmentId`：列表重建那一次登记，对象那时
        // 还在作者位置上），于是请求端与主机端用的是同一个**作者位置**算出来的数，与漂移无关。
        private static int EnvironmentId(byte kind, Component component)
        {
            if (component == null || component.transform == null) return 0;
            if (IsNpcPersonalReward(component)) return 0;
            EtgMultiplayerPlugin plugin = Instance;
            if (kind == EnvironmentMajor && plugin != null && plugin.IsExcludedMajorEnvironmentView(component)) return 0;
            if (kind == EnvironmentPedestal && plugin != null && plugin.IsReplicaOrConvertedPedestal(component as RewardPedestal)) return 0;
            if (kind == EnvironmentMinor)
            {
                int kickable = KickableEnvironmentId(component);
                if (kickable > 0) return kickable;
            }
            if (kind == EnvironmentTableSpawn) return TableId(component as FlippableCover);
            if (kind == EnvironmentMinor || kind == EnvironmentMajor || kind == EnvironmentObject
                || kind == EnvironmentChest || kind == EnvironmentPedestal)
            {
                if (plugin != null)
                {
                    int frozen = plugin.FrozenEnvironmentIdOf(kind, component);
                    if (frozen > 0) return frozen;
                }
            }
            return ComputeEnvironmentId(kind, component);
        }

        // 冻结 id 的读取：命中就返回冻结值（并计数），未命中返回 0（调用方退回现算）。
        private int FrozenEnvironmentIdOf(byte kind, Component component)
        {
            if (component == null || component.transform == null) return 0;
            int instance = component.GetInstanceID();
            if (kind == EnvironmentChest)
            {
                int chestId;
                if (environmentState.chestFrozenIdByInstance.TryGetValue(instance, out chestId) && chestId > 0)
                {
                    environmentState.environmentFrozenIdHits++;
                    return chestId;
                }
                return 0;
            }
            FrozenEnvironmentId frozen;
            if (environmentState.environmentFrozenIdByInstance.TryGetValue(instance, out frozen)
                && frozen != null && frozen.kind == kind && frozen.id > 0)
            {
                environmentState.environmentFrozenIdHits++;
                return frozen.id;
            }
            return 0;
        }

        // 冻结（**只在列表重建时**调用）：已登记的不覆盖 —— 那才是"冻结"的意义。
        private bool IsReplicaOrConvertedPedestal(RewardPedestal pedestal)
        {
            if (pedestal == null) return false;
            if (convertedBossPedestals.Contains(pedestal.GetInstanceID())) return true;
            for (int i = 0; i < replicaPedestals.Count; i++)
                if (ReferenceEquals(replicaPedestals[i], pedestal)) return true;
            return false;
        }

        internal static bool ShouldExcludeMajorEnvironmentSync(bool isNpcPersonal,
            bool isReplicaOrConvertedPedestal, bool isBashelliskBodySegment)
        {
            return isNpcPersonal || isReplicaOrConvertedPedestal || isBashelliskBodySegment;
        }

        private bool IsExcludedMajorEnvironmentView(Component component)
        {
            if (component == null) return false;
            bool isBashelliskBody = component.GetComponent<BashelliskBodyController>() != null;
            RewardPedestal pedestal = component as RewardPedestal;
            if (pedestal == null) pedestal = component.GetComponent<RewardPedestal>();
            bool isConvertedOrReplicaPedestal = pedestal != null && IsReplicaOrConvertedPedestal(pedestal);
            return ShouldExcludeMajorEnvironmentSync(false, isConvertedOrReplicaPedestal, isBashelliskBody);
        }

        private bool IsExcludedMajorBreakable(Component component)
        {
            if (component == null) return false;
            return IsNpcPersonalReward(component) || IsExcludedMajorEnvironmentView(component);
        }

        internal bool IsAuthoritativeDecoyMajor(Component component)
        {
            MajorBreakable major = component as MajorBreakable;
            return major != null && decoyEntitySync.IsHostDecoyMajorInstance(major.GetInstanceID());
        }

        private void FreezeEnvironmentId(byte kind, Component component)
        {
            if (component == null || component.transform == null) return;
            if (IsNpcPersonalReward(component)) return;
            if (kind == EnvironmentPedestal && IsReplicaOrConvertedPedestal(component as RewardPedestal)) return;
            if (kind == EnvironmentMajor && IsExcludedMajorEnvironmentView(component)) return;
            int instance = component.GetInstanceID();
            if (kind == EnvironmentChest)
            {
                if (environmentState.chestFrozenIdByInstance.ContainsKey(instance)) return;
                int chestId = ComputeEnvironmentId(EnvironmentChest, component);
                if (chestId > 0) environmentState.chestFrozenIdByInstance[instance] = chestId;
                return;
            }
            if (environmentState.environmentFrozenIdByInstance.ContainsKey(instance)) return;
            if (environmentState.environmentFrozenIdByInstance.Count >= EnvironmentFrozenIdCapacity)
            {
                // 有界：溢出就整体丢弃（下一次重建会重新冻结），并把这件事计数出来。
                environmentState.environmentFrozenIdByInstance.Clear();
                environmentState.environmentFrozenIdOverflows++;
            }
            FrozenEnvironmentId frozen = new FrozenEnvironmentId();
            frozen.kind = kind;
            frozen.id = ComputeEnvironmentId(kind, component);
            environmentState.environmentFrozenIdByInstance[instance] = frozen;
        }

        private ChestEnd ChestLedgerEnd(int id, byte kind)
        {
            EnvironmentState state;
            return id > 0 && environmentState.environmentStates.TryGetValue(id, out state) && state.kind == kind
                ? ChestEndFor(kind, state.lastStatus) : ChestEnd.Live;
        }

        private ChestEnd CurrentChestEnd(Chest chest, int incomingChestId)
        {
            int id = EnvironmentId(EnvironmentChest, chest);
            if (environmentState.completedMimicChestSources.Contains(id) || IsChestCarrySourceTerminal(id))
                return ChestEnd.Retired;
            ChestEnd end = ChestLedgerEnd(id, EnvironmentChest);
            if (incomingChestId != id && incomingChestId > 0)
            {
                ChestEnd other = ChestLedgerEnd(incomingChestId, EnvironmentChest);
                if (other > end) end = other;
            }
            ChestTerminalView view;
            if (environmentState.chestTerminalViews.TryGetValue(chest, out view) && view.end > end)
                end = view.end;
            if (end == ChestEnd.Retired) return end;
            // The Major must be the component on the same object, never a nearby
            // breakable or a revision compared against this chest's revision.
            MajorBreakable major = chest.GetComponent<MajorBreakable>();
            if (chest.IsBroken || (major != null && (major.IsDestroyed
                || ChestLedgerEnd(EnvironmentId(EnvironmentMajor, major), EnvironmentMajor) == ChestEnd.Broken)))
                return ChestEnd.Broken;
            return end == ChestEnd.Live && chest.IsOpen ? ChestEnd.Opened : end;
        }

        internal void ReFreezeEnvironmentChestId(Chest chest)
        {
            if (chest == null || chest.transform == null || IsNpcPersonalReward(chest)) return;
            int instance = chest.GetInstanceID();
            int oldId = 0;
            environmentState.chestFrozenIdByInstance.TryGetValue(instance, out oldId);
            int newId = ComputeEnvironmentId(EnvironmentChest, chest);
            if (newId <= 0) return;
            environmentState.chestFrozenIdByInstance[instance] = newId;
            if (oldId > 0 && oldId != newId)
            {
                environmentState.chestIdAliases[oldId] = newId;
                environmentState.confirmedChestOpenPositions.Remove(oldId);
                LogChestDiagThrottled("alias", "[chest-diag][freeze] alias " + oldId + " -> " + newId
                    + " pos=" + chest.transform.position);
            }
            if (chest.majorBreakable != null)
            {
                int majorInst = chest.majorBreakable.GetInstanceID();
                int majorId = ComputeEnvironmentId(EnvironmentMajor, chest.majorBreakable);
                if (majorId > 0)
                {
                    environmentState.environmentFrozenIdByInstance[majorInst] = new FrozenEnvironmentId
                    {
                        kind = EnvironmentMajor,
                        id = majorId
                    };
                }
            }
        }

        public static void FloorChestPlacerPrefix(out int __state)
        {
            __state = StaticReferenceManager.AllChests != null ? StaticReferenceManager.AllChests.Count : 0;
        }

        public static void FloorChestPlacerPostfix(int __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || StaticReferenceManager.AllChests == null) return;
            for (int i = __state; i < StaticReferenceManager.AllChests.Count; i++)
            {
                Chest placed = StaticReferenceManager.AllChests[i];
                if (placed != null) plugin.ReFreezeEnvironmentChestId(placed);
            }
        }

        // 重建时清掉"这一层已经不存在"的冻结项：用重建后的活体集合做差集，不去碰已销毁的引用。
        private void PruneFrozenEnvironmentIds(byte kind)
        {
            environmentState.environmentFrozenIdKeyScratch.Clear();
            foreach (KeyValuePair<int, FrozenEnvironmentId> pair in environmentState.environmentFrozenIdByInstance)
                if (pair.Value != null && pair.Value.kind == kind
                    && !environmentState.environmentFrozenIdLiveScratch.Contains(pair.Key))
                    environmentState.environmentFrozenIdKeyScratch.Add(pair.Key);
            for (int i = 0; i < environmentState.environmentFrozenIdKeyScratch.Count; i++)
            {
                environmentState.environmentFrozenIdByInstance.Remove(environmentState.environmentFrozenIdKeyScratch[i]);
                environmentState.environmentFrozenIdPruned++;
            }
        }

        // 原来的"按当前姿态现算"：保持原样，作为冻结未命中的回退与冻结时的取值来源。
        private static int ComputeEnvironmentId(byte kind, Component component)
        {
            if (component == null || component.transform == null) return 0;
            return ComputeEnvironmentId(kind, component.transform.position);
        }

        private static int ComputeEnvironmentId(byte kind, Vector3 position)
        {
            RoomHandler room = position.GetAbsoluteRoom();
            IntVector2 origin = room != null ? room.area.basePosition : IntVector2.Zero;
            // Small props can share a half-cell (two tabletop candles did). Preserve
            // sprite-pixel placement for breakables; table/chest/trap IDs stay unchanged.
            float precision = kind >= EnvironmentMinor && kind <= EnvironmentObject ? 16f : 2f;
            int x = Mathf.RoundToInt(position.x * precision);
            int y = Mathf.RoundToInt(position.y * precision);
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ kind) * 16777619u;
                hash = (hash ^ (uint)origin.x) * 16777619u;
                hash = (hash ^ (uint)origin.y) * 16777619u;
                hash = (hash ^ (uint)x) * 16777619u;
                hash = (hash ^ (uint)y) * 16777619u;
                return (int)(hash & 0x7fffffff);
            }
        }

        private static int TableId(FlippableCover cover)
        {
            if (cover == null) return 0;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return ComputeEnvironmentId(EnvironmentTableSpawn, cover);
            int instance = cover.GetInstanceID();
            int id;
            if (plugin.environmentState.environmentTableIdByInstance.TryGetValue(instance, out id)) return id;
            id = ComputeEnvironmentId(EnvironmentTableSpawn, cover);
            if (id > 0) plugin.environmentState.environmentTableIdByInstance[instance] = id;
            return id;
        }

        private sealed class FloorTrapTargets<T> where T : Component
        {
            private struct Entry
            {
                public T item;
                public int previous;
                public Vector3 position;
            }

            private readonly Dictionary<int, int> byId = new Dictionary<int, int>();
            private readonly List<Entry> entries = new List<Entry>();
            private readonly bool allowNearest;
            private readonly bool preferFirstExact;

            public FloorTrapTargets(bool allowNearest, bool preferFirstExact = false)
            {
                this.allowNearest = allowNearest;
                this.preferFirstExact = preferFirstExact;
            }

            public void Clear()
            {
                byId.Clear();
                entries.Clear();
            }

            public void Add(T item)
            {
                int id = EnvironmentId(EnvironmentTrap, item);
                int previous;
                byId.TryGetValue(id, out previous);
                for (int index = previous; index != 0; index = entries[index - 1].previous)
                    if (ReferenceEquals(entries[index - 1].item, item)) return;
                entries.Add(new Entry { item = item, previous = previous, position = item.transform.position });
                byId[id] = entries.Count;
            }

            public int Count { get { return entries.Count; } }

            public bool ContainsId(int id) { return byId.ContainsKey(id); }

            private static Transform LiveTransform(T item, bool active)
            {
                return item != null && item.gameObject.activeInHierarchy == active ? item.transform : null;
            }

            public T FindExact(int id, Vector2 position, bool active)
            {
                int index;
                if (!byId.TryGetValue(id, out index)) return null;
                T match = null;
                while (index != 0)
                {
                    Entry entry = entries[index - 1];
                    index = entry.previous;
                    Transform transform = LiveTransform(entry.item, active);
                    if (transform == null) continue;
                    Vector3 current = transform.position;
                    if ((!allowNearest && ((Vector2)current - position).sqrMagnitude > 64f)
                        || ((current.x != entry.position.x || current.y != entry.position.y || current.z != entry.position.z)
                            && EnvironmentId(EnvironmentTrap, entry.item) != id)) continue;
                    if (match == null || (preferFirstExact || !active ? entry.item.GetInstanceID() < match.GetInstanceID()
                        : entry.item.GetInstanceID() > match.GetInstanceID())) match = entry.item;
                }
                return match;
            }

            public T FindNearest(Vector2 position, bool active)
            {
                if (!allowNearest) return null;
                T nearest = null;
                float best = 4f;
                foreach (Entry entry in entries)
                {
                    Transform transform = LiveTransform(entry.item, active);
                    if (transform == null) continue;
                    float distance = ((Vector2)transform.position - position).sqrMagnitude;
                    if (distance < best || (distance == best && (nearest == null || entry.item.GetInstanceID() > nearest.GetInstanceID())))
                    {
                        best = distance;
                        nearest = entry.item;
                    }
                }
                return nearest;
            }
        }

        private static void ClearTrapLookupCaches()
        {
            trapIndexDungeon = null;
            trapIndexScenes = default(FloorScenes);
            trapIndexRefreshAt = 0f;
            FloorTrapIndexBackoff.Reset();
            cachedHangingTraps.Clear();
            cachedBasicTraps.Clear();
            cachedCrushDoors.Clear();
            cachedMineCartSwitches.Clear();
            cachedFlamePipes.Clear();
            cachedBraziers.Clear();
            cachedAlarmMushrooms.Clear();
        }

        private static void RebuildTrapLookupCaches(Dungeon dungeon, float now)
        {
            bool sameDungeon = ReferenceEquals(trapIndexDungeon, dungeon);
            int prevTotal = sameDungeon
                ? (cachedHangingTraps.Count + cachedBasicTraps.Count + cachedCrushDoors.Count
                    + cachedMineCartSwitches.Count + cachedFlamePipes.Count + cachedBraziers.Count
                    + cachedAlarmMushrooms.Count)
                : -1;
            cachedHangingTraps.Clear();
            cachedBasicTraps.Clear();
            cachedCrushDoors.Clear();
            cachedMineCartSwitches.Clear();
            cachedFlamePipes.Clear();
            cachedBraziers.Clear();
            cachedAlarmMushrooms.Clear();
            if (!sameDungeon) FloorTrapIndexBackoff.MissStreak = 0;
            trapIndexDungeon = dungeon;
            trapIndexScenes = new FloorScenes(dungeon);
            for (int pass = 0; trapIndexScenes.ReadRoots(pass, trapIndexRoots); pass++)
            {
                foreach (GameObject root in trapIndexRoots)
                {
                    root.GetComponentsInChildren(true, trapIndexScratch);
                    foreach (BraveBehaviour item in trapIndexScratch) IndexFloorTrap(item);
                }
            }
            trapIndexScratch.Clear();
            trapIndexRoots.Clear();
            if (FloorTrapIndexBackoff.PendingEarlyTraps.Count > 0)
            {
                for (int i = 0; i < FloorTrapIndexBackoff.PendingEarlyTraps.Count; i++)
                {
                    BraveBehaviour early = FloorTrapIndexBackoff.PendingEarlyTraps[i] as BraveBehaviour;
                    if (early != null && early.gameObject != null && trapIndexScenes.Contains(early.gameObject))
                        IndexFloorTrap(early);
                }
                FloorTrapIndexBackoff.PendingEarlyTraps.Clear();
            }
            int newTotal = cachedHangingTraps.Count + cachedBasicTraps.Count + cachedCrushDoors.Count
                + cachedMineCartSwitches.Count + cachedFlamePipes.Count + cachedBraziers.Count
                + cachedAlarmMushrooms.Count;
            float interval = FloorTrapIndexBackoff.NextRefreshInterval(
                TrapIndexRefreshSeconds, !sameDungeon || newTotal != prevTotal);
            trapIndexRefreshAt = now + interval;
        }

        public static void FloorTrapStartedPostfix(BraveBehaviour __instance)
        {
            if (__instance == null) return;
            if (trapIndexDungeon == null)
            {
                FloorTrapIndexBackoff.QueueEarly(__instance);
                return;
            }
            if (GameManager.HasInstance && GameManager.Instance.Dungeon == trapIndexDungeon
                && trapIndexScenes.Contains(__instance.gameObject))
            {
                IndexFloorTrap(__instance);
                FloorTrapIndexBackoff.OnTrapIndexed(EnvironmentId(EnvironmentTrap, __instance));
            }
        }

        private static void IndexFloorTrap(BraveBehaviour item)
        {
            if (item == null || item.transform == null) return;
            if (item is BasicTrapController) cachedBasicTraps.Add((BasicTrapController)item);
            else if (item is HangingObjectController) cachedHangingTraps.Add((HangingObjectController)item);
            else if (item is ForgeCrushDoorController) cachedCrushDoors.Add((ForgeCrushDoorController)item);
            else if (item is MineCartSwitch) cachedMineCartSwitches.Add((MineCartSwitch)item);
            else if (item is ForgeFlamePipeController) cachedFlamePipes.Add((ForgeFlamePipeController)item);
            else if (item is BrazierController) cachedBraziers.Add((BrazierController)item);
            else if (item is AlarmMushroom) cachedAlarmMushrooms.Add((AlarmMushroom)item);
        }

        private static bool IsFloorTrapIdIndexed(int id)
        {
            return cachedBasicTraps.ContainsId(id) || cachedHangingTraps.ContainsId(id)
                || cachedCrushDoors.ContainsId(id) || cachedMineCartSwitches.ContainsId(id)
                || cachedFlamePipes.ContainsId(id) || cachedBraziers.ContainsId(id) || cachedAlarmMushrooms.ContainsId(id);
        }

        private static T FindFloorTrap<T>(FloorTrapTargets<T> targets, int id, Vector2 position, bool wakeSleeping,
            float lookupRefreshAt = float.NaN, bool dedicatedAction = false)
            where T : Component
        {
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            if (dungeon == null) return null;
            if (float.IsNaN(lookupRefreshAt)) lookupRefreshAt = trapIndexRefreshAt;
            if (trapIndexDungeon != dungeon) RebuildTrapLookupCaches(dungeon, Time.unscaledTime);
            T match = targets.FindExact(id, position, true);
            if (match != null) return match;
            float now = Time.unscaledTime;
            if (now >= trapIndexRefreshAt && !FloorTrapIndexBackoff.IsNegativelyCached(id, now))
            {
                RebuildTrapLookupCaches(dungeon, now);
                match = targets.FindExact(id, position, true);
                if (match != null) return match;
            }
            if (wakeSleeping) match = targets.FindExact(id, position, false);
            if (match == null && lookupRefreshAt != trapIndexRefreshAt && !IsFloorTrapIdIndexed(id))
            {
                match = targets.FindNearest(position, true);
                bool active = match != null;
                if (!active && wakeSleeping) match = targets.FindNearest(position, false);
                // Ordinary requests and replays also address scene objects outside the floor index.
                if (match != null && !dedicatedAction && HasExactSceneTrap(id, position)) return null;
                if (active) return match;
            }
            if (match == null && !IsFloorTrapIdIndexed(id) && FloorTrapIndexBackoff.MissStreak >= 2)
                FloorTrapIndexBackoff.RecordMiss(id, now);
            if (match != null)
                Instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(match, dungeon), match.transform);
            return match;
        }

        private static HangingObjectController FindHanging(int id, Vector2 position)
        {
            return FindFloorTrap(cachedHangingTraps, id, position, false);
        }

        private static BasicTrapController FindTrap(int id, Vector2 position)
        {
            return FindFloorTrap(cachedBasicTraps, id, position, false);
        }

        private static ForgeCrushDoorController FindCrushDoor(int id, Vector2 position, float lookupRefreshAt = float.NaN)
        {
            return FindFloorTrap(cachedCrushDoors, id, position, false, lookupRefreshAt);
        }

        private static string EnvironmentSourceName(byte source)
        {
            if (source == EnvironmentSourceReporter) return "reporter";
            if (source == EnvironmentSourceDrain) return "drain";
            if (source == EnvironmentSourceHostPush) return "hostpush";
            if (source == EnvironmentSourceHostRequest) return "hostreq";
            return "state";
        }

        // R5（第 22 轮裁定）：每层开局主动把三类各重建/冻结一次 —— 复用 `EnvironmentIndexRebuild`
        // （它内部就是"一次 FindObjectsOfType + 冻结 id + 播种索引"，且自带 `EnvironmentScanAllowed()`
        // 预算闸），`cooldown = 0f` 让本层三类各只做一次不会被冷却挡住；每 tick 只做一类，摊到多帧。
        // 三类的掩码在重建末尾置位（`EnvironmentIndexRebuild` 里），齐了就会在那一处打 ENV-IDS；
        // 若到 `EnvironmentIdsWarmDeadlineSeconds` 还没齐（预算一直被占）⇒ 带 `skipped=budget` 照打一次。
        private void WarmEnvironmentKindsForIdsDump()
        {
            EnvironmentWarmupCore warmup = environmentState.warmup;
            if (!warmup.Pending) return;
            float now = Time.unscaledTime;
            if (warmup.TryArmDeadline(now, EnvironmentIdsWarmDeadlineSeconds)) return;
            if (warmup.TryReportTimeout(now))
            {
                environmentState.environmentIdsDumpSkips++;
                DumpEnvironmentIds(true);
                return;
            }
            for (byte kind = EnvironmentMinor; kind <= EnvironmentObject; kind++)
            {
                if (warmup.HasRebuilt(kind)) continue;
                bool budgetBlocked;
                if (EnvironmentIndexRebuild(kind, 0f, out budgetBlocked) || budgetBlocked)
                    return;   // 本 tick 只做一类；被预算挡下也一样，下一 tick 继续
            }
            warmup.FinishScanPass();
        }

        // R4 诊断（第 22 轮）：本层三类（锅/大件/可破坏物）都重建过之后，打**一次**有界 ENV-IDS 转储：
        // 按 kind 排序的冻结 id 列表（每类上限 `EnvironmentIdsDumpPerKindCap`），供四份日志直接差集点名
        // "哪一件物体只在某一端存在"。上限被触发时打印 `<截断> n=<总数>`，不会悄悄吃掉日志预算。
        // C-1（第 22 轮裁定）：每层一次、**有界**的 `ENV-PROBE` —— 把本层三类可破坏物的
        // `name(type)` 去重后打出来（每类 ≤32，超限 `<截断> n=`），用于判定"可破坏柱"是否本来就是
        // `MajorBreakable`/`BreakableObject`（若是 ⇒ 零产品改动，复用既有 kind=2/3 契约）。
        // 只遍历 ENV-IDS 同一时刻已经建好的列表，**不新增场景扫描**；掩码没齐（预算跳过）时照实写明。
        private void ProbeEnvironmentDestructibles()
        {
            if (!environmentState.warmup.TryBeginProbe()) return;
            StringBuilder sb = new StringBuilder();
            sb.Append("ENV-PROBE floor=").Append(myFloor);
            if (!environmentState.warmup.AllKindsRebuilt)
            {
                sb.Append(" skipped=budget");
                LogBoth(sb.ToString());
                return;
            }
            AppendEnvironmentProbeKind(sb, "minor", EnvironmentProbeKind.Minor);
            AppendEnvironmentProbeKind(sb, "major", EnvironmentProbeKind.Major);
            AppendEnvironmentProbeKind(sb, "object", EnvironmentProbeKind.Object);
            AppendEnvironmentProbeColumns(sb);
            LogBoth(sb.ToString());
        }

        private enum EnvironmentProbeKind { Minor, Major, Object }

        // C-1：`BreakableColumn`（可破坏柱）的读数段。它的"已损坏/已摧毁"是私有 `m_state`，
        // 外部读不到 ⇒ 取**原生就存在的可观测等价物**：`sprite.spriteId`（原版就是换 sprite）
        // 加身份 `name` + `PlacedPosition`（房间内稳定、可跨端逐字比对）。
        // 有界：每层一次、≤`EnvironmentProbePerKindCap` 条去重（超限 `<截断> n=`），
        // 是本层唯一一次独立场景扫描（ENV-IDS 那三条列表读不到这个类）。
        private void AppendEnvironmentProbeColumns(StringBuilder sb)
        {
            environmentState.environmentProbeEntryScratch.Clear();
            BreakableColumn[] columns = null;
            try { columns = FindObjectsOfType<BreakableColumn>(); }
            catch { columns = null; }
            int total = 0;
            if (columns != null)
            {
                for (int i = 0; i < columns.Length; i++)
                {
                    BreakableColumn column = columns[i];
                    if (column == null) continue;
                    total++;
                    IntVector2 placed = column.PlacedPosition;
                    string spriteId = "?";
                    tk2dBaseSprite sprite = column.sprite;
                    if (sprite != null) spriteId = sprite.spriteId.ToString();
                    string entry = column.name + "@" + placed.x + "," + placed.y + ":" + spriteId;
                    if (environmentState.environmentProbeEntryScratch.Contains(entry)) continue;
                    if (environmentState.environmentProbeEntryScratch.Count < EnvironmentProbePerKindCap)
                        environmentState.environmentProbeEntryScratch.Add(entry);
                }
            }
            sb.Append(" col=").Append(total).Append(" [");
            for (int i = 0; i < environmentState.environmentProbeEntryScratch.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(environmentState.environmentProbeEntryScratch[i]);
            }
            if (environmentState.environmentProbeEntryScratch.Count >= EnvironmentProbePerKindCap)
                sb.Append("...<截断> n=").Append(total);
            sb.Append(']');
        }

        private void AppendEnvironmentProbeKind(StringBuilder sb, string label, EnvironmentProbeKind kind)
        {
            environmentState.environmentProbeNameScratch.Clear();
            int total = 0;
            int count = kind == EnvironmentProbeKind.Minor ? environmentState.minorList.Count
                : kind == EnvironmentProbeKind.Major ? environmentState.majorList.Count : environmentState.breakableList.Count;
            for (int i = 0; i < count; i++)
            {
                string name = null;
                string type = null;
                Component component = null;
                if (kind == EnvironmentProbeKind.Minor)
                {
                    MinorBreakable item = environmentState.minorList[i];
                    component = item;
                    if (item != null) { name = item.name; type = "MinorBreakable"; }
                }
                else if (kind == EnvironmentProbeKind.Major)
                {
                    MajorBreakable item = environmentState.majorList[i];
                    component = item;
                    if (item != null) { name = item.name; type = "MajorBreakable"; }
                }
                else
                {
                    BreakableObject item = environmentState.breakableList[i];
                    component = item;
                    if (item != null) { name = item.name; type = item.GetType().Name; }
                }
                if (component == null) continue;
                total++;
                string entry = name + "(" + type + ")";
                if (environmentState.environmentProbeNameScratch.Contains(entry)) continue;
                if (environmentState.environmentProbeNameScratch.Count < EnvironmentProbePerKindCap)
                    environmentState.environmentProbeNameScratch.Add(entry);
            }
            sb.Append(' ').Append(label).Append('=').Append(total).Append(" [");
            for (int i = 0; i < environmentState.environmentProbeNameScratch.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(environmentState.environmentProbeNameScratch[i]);
            }
            if (environmentState.environmentProbeNameScratch.Count >= EnvironmentProbePerKindCap)
                sb.Append("...<截断> n=").Append(total);
            sb.Append(']');
        }

        private void DumpEnvironmentIds(bool budgetSkipped)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("ENV-IDS floor=").Append(myFloor);
            for (byte kind = EnvironmentMinor; kind <= EnvironmentObject; kind++)
            {
                environmentState.environmentIdsDumpScratch.Clear();
                foreach (KeyValuePair<int, FrozenEnvironmentId> pair in environmentState.environmentFrozenIdByInstance)
                    if (pair.Value != null && pair.Value.kind == kind && pair.Value.id > 0)
                        environmentState.environmentIdsDumpScratch.Add(pair.Value.id);
                environmentState.environmentIdsDumpScratch.Sort();
                int total = environmentState.environmentIdsDumpScratch.Count;
                int shown = total <= EnvironmentIdsDumpPerKindCap ? total : EnvironmentIdsDumpPerKindCap;
                sb.Append(" k").Append(kind).Append('=').Append(total).Append(" [");
                for (int i = 0; i < shown; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(environmentState.environmentIdsDumpScratch[i]);
                }
                if (shown < total) sb.Append("...<截断> n=").Append(total);
                sb.Append(']');
            }
            // 预算一直不够（战斗中的查找把扫描额度占满）时，某些 kind 根本没重建过 —— 那种情况
            // 必须写明白：`skipped=budget` 表示 k1/k2/k3 里至少有一类是"没扫到"而不是"本层没有"。
            if (budgetSkipped) sb.Append(" skipped=budget");
            LogBoth(sb.ToString());
            // C-1：同一时刻（三类都重建过 / 或预算跳过）打一次 ENV-PROBE。
            ProbeEnvironmentDestructibles();
        }

        partial void NoteHostEnvironmentResolveFound(int id);
        partial void NoteHostEnvironmentResolveMiss(int id, byte kind, Vector2 position, bool didRebuild, ref float missingUntil);

        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source, bool indexedOnly = false)
        {
            if (id <= 0 || !EnvironmentSceneReady()) return null;
            ProfileLookup();
            // 诊断（第 22 轮）：本次查找是谁发起的（ENV-MISS 里打 src=…），用于把"同一个 id 反复 miss"
            // 直接定位到调用者，而不用再靠排除法。
            environmentState.environmentResolveSource = source;
            // 这一次查找的现场（给 `LogEnvironmentResolveMiss` 读）：列表里有多少活体、最近的活体多远、
            // 索引里那个 id 是否曾因"活体不符"被剔除。都是标量写入，不分配。
            environmentState.environmentResolveListLive = 0;
            environmentState.environmentResolveNearestX1000 = -1;
            environmentState.environmentResolveIndexStale = false;
            environmentState.environmentResolveCacheExpired = false;
            // A recent miss is cached briefly so a retry storm cannot rescan
            // the whole scene for an object that no longer exists.  The entry
            // expires so an object created later is still discoverable.  Table
            // flips skip it: a table can legitimately appear right after a
            // floor load and must be matched on the next retry, not 0.5s later.
            if (kind != EnvironmentTableSpawn)
            {
                float missingUntil;
                if (environmentState.environmentIndexMissingUntil.TryGetValue(id, out missingUntil))
                {
                    if (Time.unscaledTime < missingUntil) { environmentState.environmentIndexMisses++; return null; }
                    environmentState.environmentResolveCacheExpired = true;
                    environmentState.environmentIndexMissingUntil.Remove(id);
                }
            }

            Component indexed;
            if (environmentState.environmentIndex.TryGetValue(id, out indexed))
            {
                if (IsLiveEnvironmentTarget(indexed, id, kind))
                {
                    NoteHostEnvironmentResolveFound(id);
                    environmentState.environmentIndexHits++;
                    return indexed;
                }
                environmentState.environmentIndex.Remove(id);
                environmentState.environmentIndexStale++;
                environmentState.environmentResolveIndexStale = true;   // 诊断：这个 id 曾进过索引、但被判"活体不符"
            }
            if (indexedOnly) return null;

            // The cached per-floor lists first: this is the path every request
            // actually takes, and it must not walk the scene graph.
            Component found = SearchEnvironmentLists(id, kind, position);
            if (found != null)
            {
                NoteHostEnvironmentResolveFound(id);
                IndexEnvironmentObject(id, found);
                environmentState.environmentIndexHits++;
                return found;
            }

            // Miss: the object may have been created after the list was built
            // (or this is the first lookup of the floor).  Rebuilding walks the
            // scene graph once per kind, so it is rate limited rather than run
            // per request - a request storm for a vanished object used to cost
            // a full scene scan each time.
            bool budgetBlocked;
            bool didRebuild = EnvironmentIndexRebuild(kind, EnvironmentIndexRebuildSeconds, out budgetBlocked);
            if (didRebuild)
            {
                found = SearchEnvironmentLists(id, kind, position);
                if (found != null)
                {
                    NoteHostEnvironmentResolveFound(id);
                    IndexEnvironmentObject(id, found);
                    environmentState.environmentIndexHits++;
                    return found;
                }
            }
            if (budgetBlocked)
            {
                // Out of frame budget, not a miss: leave the request pending so
                // the next frame can still resolve it, and do not poison the
                // negative cache with an answer we never looked for.
                environmentState.environmentIndexMisses++;
                return null;
            }

            if (kind != EnvironmentTableSpawn)
            {
                if (environmentState.environmentIndexMissingUntil.Count >= EnvironmentMissingCacheCapacity)
                    environmentState.environmentIndexMissingUntil.Clear();
                float nextMissingUntil = Time.unscaledTime + EnvironmentMissingCacheSeconds;
                NoteHostEnvironmentResolveMiss(id, kind, position, didRebuild, ref nextMissingUntil);
                environmentState.environmentIndexMissingUntil[id] = nextMissingUntil;
            }
            environmentState.environmentIndexMisses++;
            LogEnvironmentResolveMiss(id, kind, position);
            return null;
        }

        // One scene walk for the kind that actually missed, kept for the whole
        // floor.  Unity object references go null when the object is destroyed,
        // so entries are pruned on use instead of needing destroy
        // notifications.
        private bool EnvironmentIndexRebuild(byte kind, float cooldown)
        {
            bool budgetBlocked;
            return EnvironmentIndexRebuild(kind, cooldown, out budgetBlocked);
        }

        private static void EnvironmentObjectStarted(Component __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            MinorBreakable minor = __instance as MinorBreakable;
            MajorBreakable major = __instance as MajorBreakable;
            BreakableObject breakable = __instance as BreakableObject;
            FlippableCover table = __instance as FlippableCover;
            if (minor == null && major == null && breakable == null && table == null) return;
            if (!plugin.environmentState.environmentSceneObjects.Add(__instance)) return;
            if (minor != null) plugin.environmentState.minorList.Add(minor);
            else if (major != null) plugin.environmentState.majorList.Add(major);
            else if (breakable != null) plugin.environmentState.breakableList.Add(breakable);
            else plugin.environmentState.tableList.Add(table);
            // A Start invalidates cached lookups. Only finding the requested ID
            // (or resetting the floor) ends its sequence of failed searches.
            plugin.environmentState.environmentIndexMissingUntil.Clear();
        }

        private bool EnvironmentIndexRebuild(byte kind, float cooldown, out bool budgetBlocked)
        {
            budgetBlocked = false;
            if (kind >= environmentState.environmentKindWarm.Length) return false;
            float now = Time.unscaledTime;
            if (now < environmentState.environmentKindNextRebuildAt[kind]) return false;
            if (!EnvironmentScanAllowed())
            {
                budgetBlocked = true;
                return false;
            }
            environmentState.environmentKindNextRebuildAt[kind] = now + cooldown;
            bool cold = !environmentState.environmentKindWarm[kind];
            environmentState.environmentKindWarm[kind] = true;
            environmentState.environmentIndexRebuilds++;
            environmentState.environmentSceneObjects.RemoveWhere(item => item == null);
            if (cold) environmentState.environmentIndexScans++;
            if (kind == EnvironmentMinor)
            {
                if (cold) CollectEnvironmentSceneObjects(environmentState.minorList);
                else MergeStaticMinorBreakables();
                environmentState.minorList.RemoveAll(item => item == null);
                environmentState.environmentFrozenIdLiveScratch.Clear();
                foreach (MinorBreakable item in environmentState.minorList)
                    if (item != null)
                    {
                        environmentState.environmentFrozenIdLiveScratch.Add(item.GetInstanceID());
                        FreezeEnvironmentId(EnvironmentMinor, item);
                    }
                PruneFrozenEnvironmentIds(EnvironmentMinor);
            }
            else if (kind == EnvironmentMajor)
            {
                if (cold) CollectEnvironmentSceneObjects(environmentState.majorList);
                else MergeStaticMajorBreakables();
                environmentState.majorList.RemoveAll(item => item == null);
                environmentState.environmentFrozenIdLiveScratch.Clear();
                foreach (MajorBreakable item in environmentState.majorList)
                    if (item != null)
                    {
                        environmentState.environmentFrozenIdLiveScratch.Add(item.GetInstanceID());
                        FreezeEnvironmentId(EnvironmentMajor, item);
                    }
                PruneFrozenEnvironmentIds(EnvironmentMajor);
            }
            else if (kind == EnvironmentObject)
            {
                if (cold) CollectEnvironmentSceneObjects(environmentState.breakableList);
                environmentState.breakableList.RemoveAll(item => item == null);
                environmentState.environmentFrozenIdLiveScratch.Clear();
                foreach (BreakableObject item in environmentState.breakableList)
                    if (item != null)
                    {
                        environmentState.environmentFrozenIdLiveScratch.Add(item.GetInstanceID());
                        FreezeEnvironmentId(EnvironmentObject, item);
                    }
                PruneFrozenEnvironmentIds(EnvironmentObject);
            }
            else if (kind == EnvironmentTableSpawn)
            {
                if (cold) CollectEnvironmentSceneObjects(environmentState.tableList);
                environmentState.tableList.RemoveAll(item => item == null);
            }
            // R6-P14 (plan 9.4 step 6 "index updates by dirty marks, not full walks"):
            // the same single scene walk that fills the list also seeds the id -> object
            // index, so the first lookup of any object of this kind is a dictionary hit
            // instead of a linear walk that recomputes EnvironmentId - and therefore a
            // room lookup - for every element.  Measured list-walk items are reported next
            // to the seeded entries, so the saving is a number, not a claim.
            // R4 诊断：本层该 kind 的冻结表刚建齐 —— 三类都重建过之后打一次 ENV-IDS（每层一次）。
            if (environmentState.warmup.RecordRebuild(kind))
                DumpEnvironmentIds(false);
            SeedEnvironmentKindIndex(kind);
            return true;
        }

        private void CollectEnvironmentSceneObjects<T>(List<T> target) where T : Component
        {
            foreach (T item in target) environmentState.environmentSceneObjects.Remove(item);
            target.Clear();
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null && gm.Dungeon.data.rooms != null)
                foreach (RoomHandler room in gm.Dungeon.data.rooms)
                    if (room.hierarchyParent != null)
                        foreach (T item in room.hierarchyParent.GetComponentsInChildren<T>(true))
                            if (item != null && environmentState.environmentSceneObjects.Add(item)) target.Add(item);
            foreach (T item in UnityEngine.Object.FindObjectsOfType<T>())
                if (item != null && environmentState.environmentSceneObjects.Add(item)) target.Add(item);
            if (typeof(T) == typeof(MinorBreakable)) MergeStaticMinorBreakables();
            else if (typeof(T) == typeof(MajorBreakable)) MergeStaticMajorBreakables();
        }

        private void MergeStaticMinorBreakables()
        {
            List<MinorBreakable> all = StaticReferenceManager.AllMinorBreakables;
            if (all == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                MinorBreakable item = all[i];
                if (item != null && environmentState.environmentSceneObjects.Add(item))
                    environmentState.minorList.Add(item);
            }
        }

        private void MergeStaticMajorBreakables()
        {
            List<MajorBreakable> all = StaticReferenceManager.AllMajorBreakables;
            if (all == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                MajorBreakable item = all[i];
                if (item != null && environmentState.environmentSceneObjects.Add(item))
                    environmentState.majorList.Add(item);
            }
        }

        private void FreezeGeneratedEnvironmentIdentities()
        {
            // Native Break may move a prop before its postfix publishes. Register the
            // completed scene, including inactive rooms, before gameplay can do that.
            CollectEnvironmentSceneObjects(environmentState.minorList);
            CollectEnvironmentSceneObjects(environmentState.majorList);
            CollectEnvironmentSceneObjects(environmentState.breakableList);
            CollectEnvironmentSceneObjects(environmentState.tableList);
            foreach (MinorBreakable item in environmentState.minorList) FreezeEnvironmentId(EnvironmentMinor, item);
            foreach (MajorBreakable item in environmentState.majorList) FreezeEnvironmentId(EnvironmentMajor, item);
            foreach (BreakableObject item in environmentState.breakableList) FreezeEnvironmentId(EnvironmentObject, item);
            foreach (FlippableCover item in environmentState.tableList) TableId(item);
            if (StaticReferenceManager.AllChests != null)
            {
                for (int i = 0; i < StaticReferenceManager.AllChests.Count; i++)
                    FreezeEnvironmentId(EnvironmentChest, StaticReferenceManager.AllChests[i]);
            }
            RewardPedestal[] pedestals = UnityEngine.Object.FindObjectsOfType<RewardPedestal>();
            for (int i = 0; i < pedestals.Length; i++)
                FreezeEnvironmentId(EnvironmentPedestal, pedestals[i]);
            environmentState.environmentIndexMissingUntil.Clear();
            for (byte kind = EnvironmentMinor; kind <= EnvironmentTableSpawn; kind++)
            {
                environmentState.environmentKindWarm[kind] = true;
                SeedEnvironmentKindIndex(kind);
            }
            LogBoth("DUNGEON-OBJECTS registered minor=" + environmentState.minorList.Count + " major=" + environmentState.majorList.Count
                + " breakable=" + environmentState.breakableList.Count + " tables=" + environmentState.tableList.Count);
        }

        private void SeedEnvironmentKindIndex(byte kind)
        {
            int seeded = 0;
            if (kind == EnvironmentMinor)
            {
                for (int i = 0; i < environmentState.minorList.Count; i++)
                {
                    MinorBreakable item = environmentState.minorList[i];
                    if (item == null) continue;
                    if (IndexEnvironmentObject(EnvironmentId(kind, item), item)) seeded++;
                }
            }
            else if (kind == EnvironmentMajor)
            {
                for (int i = 0; i < environmentState.majorList.Count; i++)
                {
                    MajorBreakable item = environmentState.majorList[i];
                    if (item == null || IsExcludedMajorBreakable(item)) continue;
                    if (IndexEnvironmentObject(EnvironmentId(kind, item), item)) seeded++;
                }
            }
            else if (kind == EnvironmentObject)
            {
                for (int i = 0; i < environmentState.breakableList.Count; i++)
                {
                    BreakableObject item = environmentState.breakableList[i];
                    if (item == null) continue;
                    if (IndexEnvironmentObject(EnvironmentId(kind, item), item)) seeded++;
                }
            }
            else if (kind == EnvironmentTableSpawn)
            {
                for (int i = 0; i < environmentState.tableList.Count; i++)
                {
                    FlippableCover item = environmentState.tableList[i];
                    if (item == null) continue;
                    if (IndexEnvironmentObject(TableId(item), item))
                    {
                        environmentState.environmentTableIdByInstance[item.GetInstanceID()] = TableId(item);
                        seeded++;
                    }
                }
            }
            environmentState.environmentIdIndexSeeded += seeded;
        }

        // 解析失败**为什么**失败：每个 id 只记一行、全局最多 `EnvironmentMissLogCap` 行。
        // 第 18 轮的 `ENV-RESOLVE` 只说明"这一端没解析出来"，这行把原因钉死：
        //   ledgerDestroyed=1 ⇒ 这个 id 在本端台账里已经终态（对象早被销毁，请求是陈旧的）；
        //   indexStale=1     ⇒ 索引里曾有过它、但 `IsLiveEnvironmentTarget` 判活体不符（漂移的典型形状）；
        //   missingCache=1   ⇒ 命中"最近 miss"的负缓存（0.5 秒内不重扫）；
        //   listLive=0       ⇒ 同类活体一个都没有；nearest=none ⇒ 3 单位内没有活体。
        private void LogEnvironmentResolveMiss(int id, byte kind, Vector2 position)
        {
            environmentState.environmentResolveMisses++;
            if (environmentState.environmentMissLoggedIds.Count >= EnvironmentMissLogCap || environmentState.environmentMissLoggedIds.Contains(id)) return;
            environmentState.environmentMissLoggedIds.Add(id);
            EnvironmentState state;
            bool ledgerDestroyed = environmentState.environmentStates.TryGetValue(id, out state) && state != null && state.destroyed;
            // 诊断修正（第 20 轮）：旧字段读的是"尾部分支刚写进缓存"，恒为 1、没有信息量；
            // 真正要报的是"这条 id 曾有过负缓存条目、但已经过期"（= 重试间隔超过 0.5s 的缓存窗口）。
            bool cacheExpired = environmentState.environmentResolveCacheExpired;
            float nearest = environmentState.environmentResolveNearestX1000 < 0 ? -1f : environmentState.environmentResolveNearestX1000 / 1000f;
            LogBoth("ENV-MISS id=" + id + " kind=" + kind + " src=" + EnvironmentSourceName(environmentState.environmentResolveSource)
                + " ledgerDestroyed=" + (ledgerDestroyed ? 1 : 0)
                + " indexStale=" + (environmentState.environmentResolveIndexStale ? 1 : 0)
                + " cacheExpired=" + (cacheExpired ? 1 : 0)
                + " listLive=" + environmentState.environmentResolveListLive + " nearest="
                + (nearest < 0f ? "none" : nearest.ToString("0.###")));
            DumpEnvironmentIdDetail(id, kind, position);
        }

        // 第 27 轮诊断（只读、有界）：把 miss 现场逐实例点名 —— 本端这一层、这个 kind 的活体里
        // **离 miss 位置 8 单位内**的最多 6 具，逐条打 `实例 id:冻结 id@x,y`，并给出总数/重复 id 数/
        // 冻结表条数/"同一具被登记两次"的判据（liveFrozen 与 frozen 的差）。
        // 为什么必须这样（F.168 ⑯/⑲ 只能靠它定案）：
        //   ① 请求带的 id 与主机同一具实例的冻结 id 是否**分叉** ⇒ 看最近活体各自的 id 即可判定
        //      （若最近那具的位置就是请求位置、而它的 id ≠ missId，分叉成立且两个值都在手上）；
        //   ② `ENV-IDS` 里的**重复 id** 是"同一具登记两次"（旧键未清）还是"两具撞哈希" ⇒ 看 `dups` 与
        //      `live`/`frozen` 三个数即可区分。
        // 上限：调用点已按 id 限流（`environmentMissLoggedIds`，每层 ≤8 条），且本函数不分配新集合。
        private void DumpEnvironmentIdDetail(int missId, byte kind, Vector2 position)
        {
            environmentState.environmentIdDetailDumps++;
            environmentState.environmentIdDetailSeen.Clear();
            environmentState.environmentIdDetailDupes.Clear();
            int live = 0, liveFrozen = 0, frozenForKind = 0, sameId = 0, near = 0;
            foreach (KeyValuePair<int, FrozenEnvironmentId> pair in environmentState.environmentFrozenIdByInstance)
                if (pair.Value != null && pair.Value.kind == kind && pair.Value.id > 0) frozenForKind++;
            StringBuilder sb = new StringBuilder(160);
            if (kind == EnvironmentMinor)
            {
                for (int i = 0; i < environmentState.minorList.Count; i++)
                    NoteEnvironmentIdDetail(environmentState.minorList[i], missId, kind, position, sb,
                        ref live, ref liveFrozen, ref sameId, ref near);
            }
            else if (kind == EnvironmentMajor)
            {
                for (int i = 0; i < environmentState.majorList.Count; i++)
                    NoteEnvironmentIdDetail(environmentState.majorList[i], missId, kind, position, sb,
                        ref live, ref liveFrozen, ref sameId, ref near);
            }
            else if (kind == EnvironmentObject)
            {
                for (int i = 0; i < environmentState.breakableList.Count; i++)
                    NoteEnvironmentIdDetail(environmentState.breakableList[i], missId, kind, position, sb,
                        ref live, ref liveFrozen, ref sameId, ref near);
            }
            else if (kind == EnvironmentTableSpawn)
            {
                for (int i = 0; i < environmentState.tableList.Count; i++)
                    NoteEnvironmentIdDetail(environmentState.tableList[i], missId, kind, position, sb,
                        ref live, ref liveFrozen, ref sameId, ref near);
            }
            LogBoth("ENV-IDS-DETAIL floor=" + myFloor + " kind=" + kind + " missId=" + missId
                + " missAt=(" + position.x.ToString("0.#") + "," + position.y.ToString("0.#") + ")"
                + " live=" + live + " frozen=" + frozenForKind + " liveFrozen=" + liveFrozen
                + " sameId=" + sameId + " dups=" + environmentState.environmentIdDetailDupes.Count
                + " near8=[" + sb.ToString() + "]");
        }

        // 逐实例取数（`DumpEnvironmentIdDetail` 的循环体；`ref` 累计，不分配）。
        // 冻结值**直接查表**而不调 `FrozenEnvironmentIdOf`：后者会累加 `environmentFrozenIdHits`，
        // 诊断不该改产品的计数器读数。
        private void NoteEnvironmentIdDetail(Component item, int missId, byte kind, Vector2 position,
            StringBuilder sb, ref int live, ref int liveFrozen, ref int sameId, ref int near)
        {
            if (item == null || item.transform == null) return;
            live++;
            FrozenEnvironmentId frozen;
            if (environmentState.environmentFrozenIdByInstance.TryGetValue(item.GetInstanceID(), out frozen)
                && frozen != null && frozen.kind == kind && frozen.id > 0) liveFrozen++;
            int id = EnvironmentId(kind, item);
            if (id == missId) sameId++;
            if (!environmentState.environmentIdDetailSeen.Add(id) && !environmentState.environmentIdDetailDupes.Contains(id))
                environmentState.environmentIdDetailDupes.Add(id);
            Vector3 p = item.transform.position;
            if (((Vector2)p - position).sqrMagnitude > EnvironmentIdDetailNearSq) return;
            if (near >= EnvironmentIdDetailNearCap) return;
            near++;
            sb.Append(' ').Append(item.GetInstanceID()).Append(':').Append(id)
              .Append('@').Append(p.x.ToString("0.#")).Append(',').Append(p.y.ToString("0.#"));
        }

        private Component SearchEnvironmentLists(int id, byte kind, Vector2 position)
        {
            if (kind >= environmentState.environmentKindWarm.Length || !environmentState.environmentKindWarm[kind]) return null;
            if (kind == EnvironmentMinor)
            {
                // Frozen IDs survive native drift. A missing prop must never
                // resolve to its neighbor; distance is diagnostic only.
                float distance = 3f;
                for (int i = 0; i < environmentState.minorList.Count; i++)
                {
                    MinorBreakable item = environmentState.minorList[i];
                    if (item == null) { environmentState.environmentSceneObjects.Remove(item); environmentState.minorList.RemoveAt(i--); continue; }
                    environmentState.environmentListWalkItems++;
                    if (EnvironmentId(kind, item) == id) return item;
                    if (!item.enabled || item.IsBroken) continue;
                    environmentState.environmentResolveListLive++;
                    float d = ((Vector2)item.transform.position - position).sqrMagnitude;
                    if (d <= distance * distance)
                    {
                        distance = Mathf.Sqrt(d);
                        environmentState.environmentResolveNearestX1000 = (int)(distance * 1000f);
                    }
                }
                return null;
            }
            if (kind == EnvironmentMajor)
            {
                for (int i = 0; i < environmentState.majorList.Count; i++)
                {
                    MajorBreakable item = environmentState.majorList[i];
                    if (item == null) { environmentState.environmentSceneObjects.Remove(item); environmentState.majorList.RemoveAt(i--); continue; }
                    if (IsExcludedMajorBreakable(item)) continue;
                    environmentState.environmentListWalkItems++;
                    environmentState.environmentResolveListLive++;
                    if (EnvironmentId(kind, item) == id) return item;
                }
                return null;
            }
            if (kind == EnvironmentObject)
            {
                for (int i = 0; i < environmentState.breakableList.Count; i++)
                {
                    BreakableObject item = environmentState.breakableList[i];
                    if (item == null) { environmentState.environmentSceneObjects.Remove(item); environmentState.breakableList.RemoveAt(i--); continue; }
                    environmentState.environmentListWalkItems++;
                    environmentState.environmentResolveListLive++;
                    if (EnvironmentId(kind, item) == id) return item;
                }
                return null;
            }
            if (kind == EnvironmentTableSpawn)
            {
                // Pushed tables drift arbitrarily far from the last published
                // pose, so the id match does the identity work and position is
                // only a tie-breaker between same-id candidates.
                FlippableCover nearest = null;
                FlippableCover anyMatch = null;
                float distance = float.MaxValue;
                for (int i = 0; i < environmentState.tableList.Count; i++)
                {
                    FlippableCover cover = environmentState.tableList[i];
                    if (cover == null) { environmentState.environmentSceneObjects.Remove(cover); environmentState.tableList.RemoveAt(i--); continue; }
                    // 诊断修正（第 20 轮）：桌分支此前不给 `listLive` 计数 ⇒ ENV-MISS 里桌类恒报 0。
                    // （`environmentListWalkItems` 在桌分支依旧不计：那是既有读数口径，不改。）
                    environmentState.environmentResolveListLive++;
                    if (TableId(cover) != id) continue;
                    if (anyMatch == null) anyMatch = cover;
                    float d = ((Vector2)cover.transform.position - position).sqrMagnitude;
                    if (d <= distance) { distance = d; nearest = cover; }
                }
                if (nearest != null && distance <= 1.5f * 1.5f) return nearest;
                return anyMatch;
            }
            return null;
        }

        private static bool IsLiveEnvironmentTarget(Component target, int id, byte kind)
        {
            if (target == null) return false;
            MinorBreakable minor = target as MinorBreakable;
            if (minor != null) return kind == EnvironmentMinor && EnvironmentId(EnvironmentMinor, minor) == id;
            MajorBreakable major = target as MajorBreakable;
            if (major != null) return kind == EnvironmentMajor && EnvironmentId(EnvironmentMajor, major) == id;
            BreakableObject obj = target as BreakableObject;
            if (obj != null) return kind == EnvironmentObject && EnvironmentId(EnvironmentObject, obj) == id;
            FlippableCover cover = target as FlippableCover;
            if (cover != null) return kind == EnvironmentTableSpawn && TableId(cover) == id;
            BasicTrapController trap = target as BasicTrapController;
            if (trap != null) return kind == EnvironmentTrap && EnvironmentId(EnvironmentTrap, trap) == id;
            // D-1（第 22 轮裁定）：悬挂物（吊灯/塌方）也归 kind=6，必须能被身份判定认出来，
            // 否则它的触发状态在索引/负缓存里都会被判"活体不符"。
            HangingObjectController hanging = target as HangingObjectController;
            if (hanging != null) return kind == EnvironmentTrap && EnvironmentId(EnvironmentTrap, hanging) == id;
            return false;
        }

        private bool IndexEnvironmentObject(int id, Component component)
        {
            if (id <= 0 || component == null) return false;
            if (environmentState.environmentIndex.Count >= EnvironmentIndexCapacity) environmentState.environmentIndex.Clear();
            environmentState.environmentIndex[id] = component;
            return true;
        }

        // R6-P14: a table that our own flip moved gets a dirty index update - the id is a
        // function of the pose, so the pre-move entry is dead the moment the body moves.
        // Before this, the stale entry was only discovered on the next lookup of the old id
        // (counted as environmentIndexStale) and the new id waited for a scene rebuild.
        private string DescribeEnvironmentIndex()
        {
            return "hit" + environmentState.environmentIndexHits + "/ms" + environmentState.environmentIndexMisses + "/st" + environmentState.environmentIndexStale
                + ":rb" + environmentState.environmentIndexRebuilds + "/sc" + environmentState.environmentIndexScans
                + ":seed" + environmentState.environmentIdIndexSeeded + ":walk" + environmentState.environmentListWalkItems
                + ":tre" + environmentState.environmentTableReindexes
                + ":live" + environmentState.environmentIndex.Count
                // 身份锚定的读数：`fz` = 本层冻结了几个对象、`fzHit` = 有多少次命中冻结值、
                // `fzP` = 重建时清掉多少、`fzOv` = 容量溢出次数（应为 0）、`rmiss` = 解析 miss 次数。
                + ":fz" + environmentState.environmentFrozenIdByInstance.Count + "/" + environmentState.environmentFrozenIdHits
                + ":fzP" + environmentState.environmentFrozenIdPruned + ":fzOv" + environmentState.environmentFrozenIdOverflows
                + ":rmiss" + environmentState.environmentResolveMisses
                // 第 20 轮新增：`trk` = 推桌上报器迁移过的键数（R1 生效的直接证据）、
                // `rgive` = 排队重放被掐掉的热循环次数（R3）。
                + ":trk" + tableReKeys + ":rgive" + environmentState.environmentReplaysGaveUp
                // 第 22 轮：`tfr` = 排空循环里被改写 id 后成功处理的翻桌包数（R4b 生效的直接证据）、
                // `tfg` = 翻桌包被放弃的条数（R4c）。
                + ":tfr" + tableFlipsReKeyed + ":tfg" + environmentState.tableFlipsGaveUp
                // 第 22 轮：`idsSkip` = 因为扫描预算一直不够而"带 skipped=budget 照打"的层数。
                + ":idsSkip" + environmentState.environmentIdsDumpSkips
                // 第 26 轮：**环境请求（client→host）链路**的定向读数 —— 用于定位"客户端打碎物件在某端不收敛"
                // （environment 档稳定红）。`rsnd`=重发次数、`rept`=过期次数、`rack`=收到 ACK 次数、
                // `runk`=host 回 Unknown、`radm`=host 受理并应用（含去重）、`rdup`=重复请求数、`rackS`=host 发出 ACK 数。
                + ":r" + environmentState.environmentRequestRetries + ":rept" + environmentState.environmentRequestExpired
                + ":rq" + environmentState.environmentRequestsApplied + ":rdup" + environmentState.environmentRequestDuplicates
                + ":radm" + environmentState.environmentRequestsDeferred + ":runk" + environmentState.environmentRequestUnknown
                + ":rack" + environmentState.environmentRequestAcks + ":rackS" + environmentState.environmentAcksSent
                // 第 26 轮追加：把 Unknown 的**两个来源**分开 —— `runkN`=受理期"查不到/已终态"直接回 Unknown
                // （`ReplyEnvironmentTerminalState` 的非终态分支，`environmentUnknownReplies`）、
                // `rstale`=隔离重检（epoch/floor/generation 不匹配）、`rnoWork`=受理期"无需干活"命中次数。
                + ":runkN" + environmentState.environmentUnknownReplies + ":rnwBusy" + environmentState.environmentResolveBusyReplies + ":idd" + environmentState.environmentIdDetailDumps + ":rstale" + environmentState.environmentRequestsStale
                + ":rnoWork" + environmentState.environmentTerminalAtAdmission
                // 第 26 轮：`rnwMiss` = `AnswersWithoutWork` 因**负缓存**命中的次数（对象其实还在、只是漂移）
                // —— 若这数 >0 且 Unknown 与之吻合，即坐实"漂移物体被毒化"这条根因。
                + ":rnwMiss" + environmentState.environmentNoWorkMissingCache;
        }

        private void ReindexTableAfterMove(FlippableCover cover)
        {
            if (cover == null) return;
            int id = TableId(cover);
            // Movement does not invalidate identity. Refresh only the lookup entry.
            if (id > 0 && IndexEnvironmentObject(id, cover)) environmentState.environmentTableReindexes++;
        }
    }
}
