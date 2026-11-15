using System;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int NpcJailKeyId = 392;

        private void InstallNpcJailKeyHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(DebrisObject), "MaybeRespawnIfImportant"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcJailKeyRespawnPrefix"));
            harmony.Patch(AccessTools.Method(typeof(InteractableLock), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcJailInteractPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcJailInteractPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PlayMakerFSM), "OnEnable"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcJailFsmEnabled"));
            harmony.Patch(AccessTools.Method(typeof(PlayMakerFSM), "Start"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcJailFsmEnabled"));
        }

        public static void NpcJailInteractPrefix(InteractableLock __instance, PlayerController __0, out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null && plugin.sessionStarted && plugin.IsClient
                && __0 == GameManager.Instance.PrimaryPlayer && __instance.IsLocked
                && __instance.lockMode == InteractableLock.InteractableLockMode.NPC_JAIL;
        }

        public static void NpcJailInteractPostfix(InteractableLock __instance, bool __state)
        {
            if (__state && !__instance.IsLocked) Instance.PersistClientRecovery();
        }

        public static bool NpcJailKeyRespawnPrefix(DebrisObject __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !__instance.IsPickupObject) return true;
            NPCCellKeyItem key = __instance.GetComponentInChildren<NPCCellKeyItem>();
            NetPickup entry;
            if (key == null || !key.RespawnsIfPitfall) return true;
            key.IsBeingDestroyed = true;
            if (!plugin.netPickupsByObject.TryGetValue(key.GetInstanceID(), out entry)) return true;
            PlayerController player = GameManager.Instance.BestActivePlayer;
            Vector2 position = player != null ? player.CenterPosition
                : key.transform.position.GetAbsoluteRoom().GetCenteredVisibleClearSpot(2, 2).ToVector2();
            plugin.UnregisterPickup(entry, true);
            key.GetRidOfMinimapIcon();
            NetPickup replacement = plugin.CreateOwnedSharedPickup(entry.netId, entry.state, position, entry.owner);
            if (replacement != null && !plugin.IsClient) plugin.PublishPickupDefinition(replacement);
            return false;
        }
    }
}
