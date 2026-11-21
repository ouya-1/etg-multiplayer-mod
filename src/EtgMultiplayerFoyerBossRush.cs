using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo RushShortcuts = AccessTools.Field(typeof(ShortcutElevatorController), "availableShortcuts");
        private static readonly FieldInfo RushSelection = AccessTools.Field(typeof(ShortcutElevatorController), "m_selectedShortcutIndex");
        private static readonly FieldInfo RushPaid = AccessTools.Field(typeof(ShortcutElevatorController), "m_bossRushValid");
        private static readonly FieldInfo RushRotating = AccessTools.Field(typeof(ShortcutElevatorController), "m_isRotating");
        private static readonly FieldInfo RushDeparting = AccessTools.Field(typeof(ShortcutElevatorController), "m_isDeparting");
        private ShortcutElevatorController foyerRushElevator;
        private SpeculativeRigidbody foyerRushFloor;
        private ShortcutDefinition? foyerRushSelection;
        private bool foyerRushFrozen;

        private void InstallFoyerBossRushHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(ShortcutElevatorController), "OnElevatorTriggerEnter"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("FoyerBossRushPrefix")));
            harmony.Patch(AccessTools.Method(typeof(ShortcutElevatorController), "HandleRushTriggerEntered"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("FoyerBossRushPaymentPrefix")));
        }

        public static bool FoyerBossRushPaymentPrefix(ShortcutElevatorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !GameManager.Instance.IsFoyer) return true;
            ShortcutDefinition? choice = ReadFoyerRushSelection(__instance);
            if (!choice.HasValue || !choice.Value.IsBossRush || (bool)RushPaid.GetValue(__instance)) return true;
            TextBoxManager.ShowInfoBox(__instance.transform.position + new Vector3(0f, 2f, 0f),
                __instance.transform, 5f, MenuText("Boss Rush is started and paid for by the host; clients do not need to pay.",
                    "Boss Rush由主机发起并支付，客机无需付款"));
            return false;
        }

        private static ShortcutDefinition? ReadFoyerRushSelection(ShortcutElevatorController elevator)
        {
            if (elevator == null || RushShortcuts == null || RushSelection == null) return null;
            List<ShortcutDefinition> choices = RushShortcuts.GetValue(elevator) as List<ShortcutDefinition>;
            int selected = (int)RushSelection.GetValue(elevator);
            return choices != null && selected >= 0 && selected < choices.Count ? choices[selected] : (ShortcutDefinition?)null;
        }

        private bool FoyerRushAvailable()
        {
            GameManager gm = GameManager.Instance;
            ShortcutDefinition? choice = ReadFoyerRushSelection(foyerRushElevator);
            return gm != null && gm.IsFoyer && !gm.IsLoadingLevel && !gm.IsPaused
                && choice.HasValue
                && (!foyerRushFrozen || choice.Equals(foyerRushSelection))
                && foyerRushFloor != null && foyerRushFloor.renderer != null && foyerRushFloor.renderer.enabled
                && ((!choice.Value.IsBossRush && !choice.Value.IsSuperBossRush)
                    || (RushPaid != null && (bool)RushPaid.GetValue(foyerRushElevator)))
                && RushRotating != null && !(bool)RushRotating.GetValue(foyerRushElevator)
                && RushDeparting != null && !(bool)RushDeparting.GetValue(foyerRushElevator);
        }

        private bool FoyerRushContains(int slot)
        {
            Vector2 point;
            bool connected;
            ObserveFoyerSlot(slot, out point, out connected);
            if (!connected || !IsFinite(point.x) || !IsFinite(point.y)) return false;
            if (slot == mySlot)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (player == null) return false;
                point = player.SpriteBottomCenter.XY();
            }
            return foyerRushFloor.ContainsPoint(point, int.MaxValue, true);
        }

        private bool UseFoyerRushAssembly()
        {
            if (foyerRushFrozen) return true;
            // A front-door prepare cannot be redirected by a later elevator collision.
            return lobbyStage == 0 && FoyerRushAvailable() && FoyerRushContains(mySlot);
        }

        private byte FoyerRushAssemblyMask()
        {
            if (!FoyerRushAvailable()) return 0;
            byte mask = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
                if (FoyerRushContains(slot)) mask |= (byte)(1 << slot);
            return (byte)(mask & lobbyMembers & lobbyFoyerMask & ~lobbyHoldMask);
        }

        private void FreezeFoyerRushEntry()
        {
            foyerRushFrozen = UseFoyerRushAssembly();
            foyerRushSelection = foyerRushFrozen ? ReadFoyerRushSelection(foyerRushElevator) : null;
        }

        private void ResetFoyerRushEntry()
        {
            foyerRushFrozen = false;
            foyerRushSelection = null;
            foyerRushElevator = null;
            foyerRushFloor = null;
        }

        public static bool FoyerBossRushPrefix(ShortcutElevatorController __instance,
            SpeculativeRigidbody otherSpecRigidbody, SpeculativeRigidbody sourceSpecRigidbody)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameManager gm = GameManager.Instance;
            if (plugin == null || gm == null || !gm.IsFoyer || (!plugin.hosting && !plugin.IsClient)) return true;
            // The client follows the host's descriptor, even if its local rotator selected a different entry.
            if (plugin.IsClient) return false;
            if (otherSpecRigidbody == null || otherSpecRigidbody.GetComponent<PlayerController>() != gm.PrimaryPlayer) return false;
            if (!plugin.sessionStarted && plugin.lobbyStage == 0)
            {
                plugin.foyerRushElevator = __instance;
                plugin.foyerRushFloor = sourceSpecRigidbody;
            }
            if (__instance != plugin.foyerRushElevator || sourceSpecRigidbody != plugin.foyerRushFloor) return false;
            // Only the original collision may start the native coroutine, after the shared prepare commits.
            return plugin.sessionStarted && plugin.foyerRushFrozen && plugin.lobbyLoadMembers != 0
                && plugin.FoyerRushAssemblyMask() == plugin.lobbyLoadMembers;
        }

        // The first collision arms the shared prepare and is deliberately swallowed. Once the
        // host commits that frozen entry, start the same native loader without requiring a
        // second collision; its captured next index is the first Boss Rush floor (1).
        private void StartFrozenFoyerRush()
        {
            if (!foyerRushFrozen || lobbyLoadMembers == 0 || !foyerRushSelection.HasValue
                || (!foyerRushSelection.Value.IsBossRush && !foyerRushSelection.Value.IsSuperBossRush)
                || IsClient || GameManager.Instance == null) return;
            GameManager.Instance.CurrentGameMode = foyerRushSelection.Value.IsSuperBossRush
                ? GameManager.GameMode.SUPERBOSSRUSH : GameManager.GameMode.BOSSRUSH;
            GameManager.Instance.DelayedLoadBossrushFloor(0.5f);
        }
    }
}
