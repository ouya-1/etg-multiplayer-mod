using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class BossWallBinding
        {
            public BulletKingWallOpenDoer wall;
            public Dungeon dungeon;
            public RoomHandler room;
            public bool completed;
            public float retryAt;
        }

        private const byte BossWallCompletedFlag = 8;
        private const int BossWallCapacity = 256;
        private static readonly MethodInfo NativeBossWallClear = AccessTools.Method(typeof(BulletKingWallOpenDoer), "OnBossKill");
        // The native callback is irreversible; retain completion across a same-dungeon network reset.
        private static readonly List<BossWallBinding> bossWallBindings = new List<BossWallBinding>();
        private static BulletKingWallOpenDoer bossWallReplay;
        private int bossWallCursor;

        private void InstallBossWallHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BulletKingWallOpenDoer), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossWallStartPostfix"));
            harmony.Patch(NativeBossWallClear,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossWallClearPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossWallClearPostfix"));
        }

        private static void PruneBossWallBindings(Dungeon dungeon)
        {
            bossWallBindings.RemoveAll(binding => binding.dungeon != dungeon || dungeon == null
                || dungeon.data == null || !dungeon.data.rooms.Contains(binding.room));
        }

        public static void BossWallStartPostfix(BulletKingWallOpenDoer __instance)
        {
            if (__instance == null || !GameManager.HasInstance) return;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            if (dungeon == null || dungeon.data == null || NativeBossWallClear == null) return;
            PruneBossWallBindings(dungeon);
            foreach (BossWallBinding binding in bossWallBindings)
                if (binding.wall == __instance) return;
            if (bossWallBindings.Count >= BossWallCapacity) return;
            // Bind the actual native subscription, not a nearby room or a matching object name.
            RoomHandler owner = null;
            foreach (RoomHandler room in dungeon.data.rooms)
            {
                if (room.OnEnemiesCleared == null) continue;
                foreach (Delegate callback in room.OnEnemiesCleared.GetInvocationList())
                    if (ReferenceEquals(callback.Target, __instance) && callback.Method == NativeBossWallClear)
                    {
                        if (owner != null && owner != room) return;
                        owner = room;
                    }
            }
            if (owner != null)
                bossWallBindings.Add(new BossWallBinding { wall = __instance, dungeon = dungeon, room = owner });
        }

        public static bool BossWallClearPrefix(BulletKingWallOpenDoer __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || __instance == bossWallReplay;
        }

        private static bool BossWallNativeOpen(BulletKingWallOpenDoer wall)
        {
            return wall != null && wall.specRigidbody != null && wall.specRigidbody.PixelColliders != null
                && wall.specRigidbody.PixelColliders.Count > 5
                && !wall.specRigidbody.PixelColliders[4].Enabled && !wall.specRigidbody.PixelColliders[5].Enabled;
        }

        public static void BossWallClearPostfix(BulletKingWallOpenDoer __instance)
        {
            if (!BossWallClearPrefix(__instance) || !BossWallNativeOpen(__instance)) return;
            foreach (BossWallBinding binding in bossWallBindings)
                if (binding.wall == __instance && GameManager.HasInstance
                    && binding.dungeon == GameManager.Instance.Dungeon)
                {
                    binding.completed = true;
                    EtgMultiplayerPlugin plugin = Instance;
                    if (plugin != null) plugin.PublishNetworkRoom(binding.room);
                    return;
                }
        }

        private static byte BossWallRoomFlag(RoomHandler room)
        {
            if (!GameManager.HasInstance) return 0;
            bool found = false;
            foreach (BossWallBinding binding in bossWallBindings)
                if (binding.dungeon == GameManager.Instance.Dungeon && binding.room == room)
                {
                    found = true;
                    if (!binding.completed) return 0;
                }
            return found ? BossWallCompletedFlag : (byte)0;
        }

        private void TickBossWalls()
        {
            if (!sessionStarted || !IsClient || !CanCreateEnemyDummies()) return;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            int remaining = bossWallBindings.Count, budget = 4;
            while (remaining-- > 0 && budget > 0)
            {
                if (bossWallCursor >= bossWallBindings.Count) bossWallCursor = 0;
                BossWallBinding binding = bossWallBindings[bossWallCursor++];
                if (binding.completed || binding.dungeon != dungeon || binding.wall == null
                    || !dungeon.data.rooms.Contains(binding.room) || binding.retryAt > Time.unscaledTime) continue;
                NetworkRoom state;
                if (!networkRooms.TryGetValue(NetworkRoomKey(binding.room.area.basePosition), out state)
                    || (state.flags & BossWallCompletedFlag) == 0 || (state.flags & 1) != 0 || state.enemies != 0) continue;
                budget--;
                binding.retryAt = Time.unscaledTime + 0.75f;
                BulletKingWallOpenDoer previous = bossWallReplay;
                bossWallReplay = binding.wall;
                try
                {
                    // Only the subscribed wall handler: the room delegate also grants rewards and progress.
                    NativeBossWallClear.Invoke(binding.wall, null);
                    if (BossWallNativeOpen(binding.wall))
                    {
                        binding.completed = true;
                        LogBoth("Boss wall native replay completed in " + binding.room.GetRoomName());
                    }
                }
                catch (Exception error) { EnvironmentLogThrottled("boss-wall-replay", "Boss wall native replay failed: " + error.Message); }
                finally { bossWallReplay = previous; }
            }
        }

        private void ClearBossWalls()
        {
            PruneBossWallBindings(GameManager.HasInstance ? GameManager.Instance.Dungeon : null);
            foreach (BossWallBinding binding in bossWallBindings) binding.retryAt = 0f;
            bossWallCursor = 0;
        }
    }
}
