using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class RainbowLootGroup
    {
        private readonly Chest chest;
        private readonly HashSet<Guid> selectedOwners = new HashSet<Guid>();

        private RainbowLootGroup(Chest chest)
        {
            this.chest = chest;
        }

        internal static IEnumerator Register(EtgMultiplayerPlugin host, Chest chest, List<DebrisObject> items)
        {
            if (chest.majorBreakable != null) chest.majorBreakable.Break(Vector2.zero);
            RainbowLootGroup group = new RainbowLootGroup(chest);
            foreach (DebrisObject debris in items)
            {
                if (debris == null) continue;
                host.RegisterRainbowOption(debris.GetComponentInChildren<PickupObject>(), group);
            }
            yield break;
        }

        internal bool HasSelected(Guid owner)
        {
            return selectedOwners.Contains(owner);
        }

        internal void Select(EtgMultiplayerPlugin host, Guid owner)
        {
            selectedOwners.Add(owner);
            host.RetireRainbowAlternatives(this, owner);
        }

        internal void ShowLocalNote()
        {
            if (chest != null)
                LootEngine.SpawnBowlerNote(GameManager.Instance.RewardManager.BowlerNotePostRainbow,
                    chest.transform.position.XY() + new Vector2(1f, 1.5f),
                    chest.transform.position.GetAbsoluteRoom(), doPoof: true);
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        public static bool RainbowLootProcessingPrefix(Chest __instance, List<DebrisObject> items,
            ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || IsNpcPersonalReward(__instance)) return true;
            __result = RainbowLootGroup.Register(plugin, __instance, items);
            return false;
        }
    }
}
