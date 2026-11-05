using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RainbowLootGroup
        {
            public Chest chest;
            public readonly HashSet<Guid> selectedOwners = new HashSet<Guid>();
        }

        private void InstallRainbowLootHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Chest), "HandleRainbowRunLootProcessing"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "RainbowLootProcessingPrefix"));
        }

        public static bool RainbowLootProcessingPrefix(Chest __instance, List<DebrisObject> items,
            ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return true;
            __result = plugin.RegisterRainbowLoot(__instance, items);
            return false;
        }

        private IEnumerator RegisterRainbowLoot(Chest chest, List<DebrisObject> items)
        {
            if (chest.majorBreakable != null) chest.majorBreakable.Break(Vector2.zero);
            RainbowLootGroup group = new RainbowLootGroup { chest = chest };
            foreach (DebrisObject debris in items)
            {
                if (debris == null) continue;
                PickupObject pickup = debris.GetComponentInChildren<PickupObject>();
                PickupState state = CapturePickupState(pickup);
                if (state == null) continue;
                pendingLocalDrops.Remove(pickup.GetInstanceID());
                RegisterPersonalWorldLoot(pickup, state, false, group);
            }
            yield break;
        }

        private void CommitRainbowChoice(NetPickup choice)
        {
            RainbowLootGroup group = choice.rainbowGroup;
            if (group == null) return;
            choice.rainbowGroup = null;
            group.selectedOwners.Add(choice.owner);
            List<NetPickup> remaining = new List<NetPickup>();
            foreach (NetPickup entry in netPickupsById.Values)
                if (entry.rainbowGroup == group && entry.owner == choice.owner) remaining.Add(entry);
            foreach (NetPickup entry in remaining) CommitHostPickup(entry, 255);
            if (choice.owner == participantId && group.chest != null)
                LootEngine.SpawnBowlerNote(GameManager.Instance.RewardManager.BowlerNotePostRainbow,
                    group.chest.transform.position.XY() + new Vector2(1f, 1.5f),
                    group.chest.transform.position.GetAbsoluteRoom(), doPoof: true);
        }
    }
}
