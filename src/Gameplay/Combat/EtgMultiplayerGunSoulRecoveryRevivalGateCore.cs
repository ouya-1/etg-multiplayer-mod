using System.Collections;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunSoulRecoveryRevivalGateCore
        {
            private GunSoulRecoveryRevival gunSoulRecoveryRevival, startingGunSoulRecoveryRevival;

            internal GunSoulRecoveryRevival Persistent { get { return gunSoulRecoveryRevival; } }

            internal GunSoulRecoveryRevival BeginJournalRevival(PlayerController player, DungeonData data,
                GunSoulRecovery saved, int deaths, int floor, uint epoch, uint sequence, Vector3 position)
            {
                gunSoulRecoveryRevival = new GunSoulRecoveryRevival {
                    player = player, data = data, saved = saved, deaths = deaths, floor = floor,
                    epoch = epoch, sequence = sequence, position = position };
                return gunSoulRecoveryRevival;
            }

            internal void BeginSelectedClientRevival(PlayerController player, DungeonData data,
                int deaths, int floor, uint epoch, uint sequence)
            {
                gunSoulRecoveryRevival = new GunSoulRecoveryRevival {
                    player = player, data = data, deaths = deaths, floor = floor, epoch = epoch, sequence = sequence };
            }

            internal void ObserveResurrection(EtgMultiplayerPlugin plugin, PlayerController player, ref IEnumerator result)
            {
                GunSoulRecoveryRevival revival = startingGunSoulRecoveryRevival;
                if (revival == null || revival.player != player) return;
                revival.resurrection = new GunSoulRecoveryNativeIterator(plugin, revival, result);
                result = revival.resurrection;
            }

            internal void ContinueJournalReset(EtgMultiplayerPlugin plugin, PlayerController player, GunSoulRecoveryRevival revival)
            {
                ContinueNativeReset(plugin, player, revival, false);
            }

            internal void ContinueSelectedReset(EtgMultiplayerPlugin plugin, PlayerController player)
            {
                ContinueNativeReset(plugin, player, null, true);
            }

            private void ContinueNativeReset(EtgMultiplayerPlugin plugin, PlayerController player,
                GunSoulRecoveryRevival journal, bool selectedReset)
            {
                PlayerController previousPlayer = plugin.cookieRevivingPlayer;
                GunSoulRecoveryRevival previousRevival = startingGunSoulRecoveryRevival;
                plugin.cookieRevivingPlayer = player;
                // A host selected reset does not capture a resurrection. Journal replay uses its own
                // record even if a callback replaced the persistent revival during player preparation.
                startingGunSoulRecoveryRevival = selectedReset ? (plugin.IsClient ? gunSoulRecoveryRevival : null) : journal;
                try { AccessTools.Method(typeof(PlayerController), "ContinueDarkSoulResetCoop").Invoke(player, null); }
                finally
                {
                    plugin.cookieRevivingPlayer = previousPlayer;
                    startingGunSoulRecoveryRevival = previousRevival;
                }
            }

            internal void ClearRevival()
            {
                GunSoulRecoveryRevival revival = gunSoulRecoveryRevival;
                gunSoulRecoveryRevival = null;
                if (revival == null) return;
                foreach (GunSoulRecoveryNativeIterator routine in new[] { revival.resurrection, revival.landing })
                {
                    if (routine == null) continue;
                    if (revival.player != null) revival.player.StopCoroutine(routine);
                    routine.Dispose();
                }
            }
        }
    }
}
