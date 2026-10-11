using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // "Moderate room capacity": with four players, native floors feel
        // cramped in corridor-sized combat rooms.  During a multiplayer
        // session the procedural generator's room tables bias their
        // selection weights toward larger NORMAL rooms - no geometry is
        // stretched, only the pick probability shifts.  Every process in the
        // session applies the identical deterministic bias, so the shared
        // seed still produces byte-identical layouts on all four machines.
        private const int MediumRoomMinWidth = 15;
        private const int MediumRoomMinHeight = 11;
        private const int SmallRoomMaxWidth = 11;
        private const float MediumRoomWeightBoost = 3f;
        private const float SmallRoomWeightDamp = 0.6f;

        private readonly Dictionary<WeightedRoom, float> originalRoomWeights =
            new Dictionary<WeightedRoom, float>();
        private bool roomCapacityBoosted;
        private long roomCapacityBoostedRooms, roomCapacityDampenedRooms;

        private void InstallRoomCapacityHooks(Harmony harmony)
        {
            try
            {
                harmony.Patch(typeof(GenericRoomTable).GetMethod("GetCompiledList"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)
                        .GetMethod("RoomCapacityCompiledListPostfix")));
                LogBoth("Room capacity weight hooks applied.");
            }
            catch (Exception e) { LogBoth("Room capacity hook failed: " + e.Message); }
        }

        public static void RoomCapacityCompiledListPostfix(GenericRoomTable __instance, List<WeightedRoom> __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __result == null) return;
            try { plugin.ApplyRoomCapacityWeights(__result); }
            catch (Exception) { }
        }

        private void ApplyRoomCapacityWeights(List<WeightedRoom> rooms)
        {
            // 2026-09-19（用户要求）：**本 Mod 唯一的地图生成改动已停用**，恢复原版生成。
            // 这段代码改的是房间选择权重，A/B 实测它确实会改变布局（同种子下 layout 由 4B14ACD3
            // 变成 5B56DB9C），但四端在"开/关"两种状态下**都一致**，所以它不是"主机与队友布局不同"
            // 的成因。停用它的理由是：只要它还开着，"同种子必须同布局"就多一个可能失效的环节，
            // 而排障阶段要先把变量收敛到原版。恢复方法：取消下面的注释块并把 return 去掉。
            if (roomCapacityBoosted) RestoreRoomCapacityWeights();
            return;
            /*
            if (!sessionStarted)
            {
                // Outside a session (solo play, foyer, post-leave) the shared
                // ScriptableObject weights must stay vanilla.
                if (roomCapacityBoosted) RestoreRoomCapacityWeights();
                return;
            }
            bool changed = false;
            for (int i = 0; i < rooms.Count; i++)
            {
                WeightedRoom weighted = rooms[i];
                if (weighted == null || weighted.room == null) continue;
                float original;
                if (!originalRoomWeights.TryGetValue(weighted, out original))
                {
                    original = weighted.weight;
                    originalRoomWeights[weighted] = original;
                }
                float factor = 1f;
                if (weighted.room.category == PrototypeDungeonRoom.RoomCategory.NORMAL)
                {
                    int width = weighted.room.Width, height = weighted.room.Height;
                    if (width >= MediumRoomMinWidth && height >= MediumRoomMinHeight) factor = MediumRoomWeightBoost;
                    else if (width <= SmallRoomMaxWidth) factor = SmallRoomWeightDamp;
                }
                float target = original * factor;
                if (weighted.weight != target)
                {
                    weighted.weight = target;
                    changed = true;
                    if (factor > 1f) roomCapacityBoostedRooms++;
                    else if (factor < 1f) roomCapacityDampenedRooms++;
                }
            }
            if (!roomCapacityBoosted && (roomCapacityBoostedRooms > 0 || roomCapacityDampenedRooms > 0))
            {
                roomCapacityBoosted = true;
                LogBoth("Room capacity bias active: medium+ normal rooms x" + MediumRoomWeightBoost
                    + " (>= " + MediumRoomMinWidth + "x" + MediumRoomMinHeight
                    + "), small rooms x" + SmallRoomWeightDamp + " (<= " + SmallRoomMaxWidth + " wide).");
            }
            else if (changed && roomCapacityBoostedRooms % 500 == 0 && roomCapacityBoostedRooms > 0)
                LogBoth("Room capacity weights applied (boosted=" + roomCapacityBoostedRooms
                    + " dampened=" + roomCapacityDampenedRooms + ")");
            */
        }

        private void RestoreRoomCapacityWeights()
        {
            foreach (KeyValuePair<WeightedRoom, float> pair in originalRoomWeights)
                if (pair.Key != null) pair.Key.weight = pair.Value;
            originalRoomWeights.Clear();
            roomCapacityBoosted = false;
            roomCapacityBoostedRooms = roomCapacityDampenedRooms = 0;
            LogBoth("Room capacity weights restored to vanilla.");
        }

        // Test/diagnostic hook: area histogram of a generated floor.
        private string DescribeRoomCapacity(Dungeonator.DungeonData data)
        {
            if (data == null || data.rooms == null) return "no data";
            int medium = 0, small = 0, other = 0;
            foreach (Dungeonator.RoomHandler room in data.rooms)
            {
                if (room == null || room.area == null) continue;
                if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.NORMAL)
                {
                    if (room.area.dimensions.x >= MediumRoomMinWidth && room.area.dimensions.y >= MediumRoomMinHeight) medium++;
                    else if (room.area.dimensions.x <= SmallRoomMaxWidth) small++;
                    else other++;
                }
            }
            return "medium+=" + medium + " mid=" + other + " small=" + small;
        }

        private void ResetRoomCapacityState()
        {
            RestoreRoomCapacityWeights();
        }
    }
}
