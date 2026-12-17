using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int HeartStorageDropSource = -1678001;
        private uint heartLastNativeWithdrawTxn;
        private sealed class HeartStorageDropOrigin
        {
            public uint transaction, epoch;
            public int floor;
        }
        private HeartStorageDropOrigin heartStorageSpawning;
        private readonly Dictionary<int, HeartStorageDropOrigin> heartStorageDropSources =
            new Dictionary<int, HeartStorageDropOrigin>();
        private readonly Dictionary<ulong, int> heartStoragePaidDrops = new Dictionary<ulong, int>();
        private readonly HashSet<HeartStorageDropOrigin> pendingHeartStorageDropSpawns = new HashSet<HeartStorageDropOrigin>();

        private void InstallHeartStorageDropHooks(Harmony harmony)
        {
            MethodInfo delayed = AccessTools.Method(typeof(HeartDispenser), "DelayedSpawnHalfHeart");
            harmony.Patch(AccessTools.Method(typeof(HeartDispenser), "Interact"), prefix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("HeartStorageWithdrawCapacityPrefix")));
            harmony.Patch(AccessTools.EnumeratorMoveNext(delayed), transpiler: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("HeartStorageSpawnTranspiler")));
            harmony.Patch(delayed, postfix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("HeartStorageDelayedSpawnPostfix")));
        }

        public static bool HeartStorageWithdrawCapacityPrefix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.HeartStorageOn() || HeartDispenser.CurrentHalfHeartsStored <= 0
                || __0.healthHaver.GetCurrentHealthPercentage() >= 1f || plugin.heartLocalHalfHearts > 0
                || plugin.CanAdmitLocalPickupDrop();
        }

        public static IEnumerable<CodeInstruction> HeartStorageSpawnTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo spawn = AccessTools.Method(typeof(LootEngine), "SpawnItem");
            MethodInfo replacement = typeof(EtgMultiplayerPlugin).GetMethod("HeartStorageSpawnItem");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(spawn)) instruction.operand = replacement;
                yield return instruction;
            }
        }

        public static void HeartStorageDelayedSpawnPostfix(ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.HeartStorageOn()) return;
            HeartStorageDropOrigin origin = new HeartStorageDropOrigin();
            origin.transaction = plugin.heartLastNativeWithdrawTxn;
            origin.epoch = plugin.sessionEpoch;
            origin.floor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter;
            if (plugin.IsClient && origin.transaction != 0) plugin.pendingHeartStorageDropSpawns.Add(origin);
            __result = plugin.TrackHeartStorageSpawn(__result, origin);
        }

        private IEnumerator TrackHeartStorageSpawn(IEnumerator original, HeartStorageDropOrigin origin)
        {
            try
            {
                while (true)
                {
                    if (!sessionStarted || sessionEpoch != origin.epoch
                        || origin.floor != (IsClient ? myFloor : hostFloorCounter)) yield break;
                    HeartStorageDropOrigin previous = heartStorageSpawning;
                    heartStorageSpawning = origin;
                    bool running;
                    try { running = original.MoveNext(); }
                    finally { heartStorageSpawning = previous; }
                    if (!running) yield break;
                    yield return original.Current;
                }
            }
            finally { pendingHeartStorageDropSpawns.Remove(origin); }
        }

        public static DebrisObject HeartStorageSpawnItem(GameObject item, Vector3 position, Vector2 direction,
            float force, bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableHeightBoost)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.heartStorageSpawning == null)
                return LootEngine.SpawnItem(item, position, direction, force,
                    invalidUntilGrounded, doDefaultItemPoof, disableHeightBoost);
            bool previous = plugin.spawningSharedPickup;
            plugin.pickupsLocalState.spawn.Enter();
            DebrisObject debris;
            try
            {
                debris = LootEngine.SpawnItem(item, position, direction, force,
                    invalidUntilGrounded, doDefaultItemPoof, disableHeightBoost);
            }
            finally { plugin.pickupsLocalState.spawn.Restore(previous); }
            PickupObject pickup = debris != null ? debris.GetComponent<PickupObject>() : null;
            plugin.pendingHeartStorageDropSpawns.Remove(plugin.heartStorageSpawning);
            if (pickup != null && plugin.heartStorageSpawning.transaction != 0)
            {
                plugin.heartStorageDropSources[pickup.GetInstanceID()] = plugin.heartStorageSpawning;
                plugin.ObserveLocalDrop(pickup, debris);
            }
            return debris;
        }

        private static bool IsHeartStorageDrop(PickupState state)
        {
            return state != null && state.kind == 4 && state.timeCooldown == 0.5f && state.roomCooldown == 0
                && state.extra.Count == 2 && state.extra[0] is int && (int)state.extra[0] == HeartStorageDropSource
                && state.extra[1] is int && (int)state.extra[1] != 0;
        }
    }
}
