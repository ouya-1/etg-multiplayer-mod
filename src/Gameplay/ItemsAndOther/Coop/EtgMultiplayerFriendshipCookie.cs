using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ActiveProfileRevive = 12;
        private sealed class FriendshipCookieRevivalLeaseCore
        {
            private PlayerController cookieRevivingPlayer;
            private IEnumerator cookieRevival;

            internal PlayerController Player { get { return cookieRevivingPlayer; } }
            internal IEnumerator Routine { get { return cookieRevival; } }

            internal void StartRevival(EtgMultiplayerPlugin owner, PlayerController player)
            {
                cookieRevivingPlayer = player;
                cookieRevival = owner.RunCookieRevival(cookieRevivingPlayer);
                owner.StartCoroutine(cookieRevival);
            }

            internal void NativeCompleted() { cookieRevival = null; }

            internal void ReleaseAfterRevival()
            {
                cookieRevivingPlayer = null;
                cookieRevival = null;
            }

            internal IEnumerator TakeForCancellation()
            {
                IEnumerator routine = cookieRevival;
                cookieRevival = null;
                cookieRevivingPlayer = null;
                return routine;
            }

            internal PlayerController BorrowForGunSoulReset(PlayerController player)
            {
                PlayerController previous = cookieRevivingPlayer;
                cookieRevivingPlayer = player;
                return previous;
            }

            internal void RestoreAfterGunSoulReset(PlayerController previous) { cookieRevivingPlayer = previous; }

            internal IEnumerator ScopeGunSoulIterator(IEnumerator native, PlayerController player)
            {
                return new ScopedNativeIterator<PlayerController>(native, player,
                    () => cookieRevivingPlayer, current => cookieRevivingPlayer = current, null);
            }
        }

        private readonly FriendshipCookieRevivalLeaseCore cookieRevivalLease = new FriendshipCookieRevivalLeaseCore();
        private PlayerController cookieRevivingPlayer { get { return cookieRevivalLease.Player; } }
        private IEnumerator cookieRevival { get { return cookieRevivalLease.Routine; } }
        private bool cookieRevivalAborted;

        public static bool FriendshipCookieCanBeUsed(HealPlayerItem __instance, PlayerController user,
            ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance.PickupObjectId != 412) return true;
            __result = plugin.LocalVitalsReady() && user == GameManager.Instance.PrimaryPlayer
                && plugin.FindCookieTarget(user.CenterPosition, plugin.IsClient ? plugin.mySlot : 0) >= 0;
            return false;
        }

        private int FindCookieTarget(Vector2 origin, int initiator)
        {
            if (settlementPending || settlementFinalized || IsCoopDown(initiator)) return -1;
            int selected = -1;
            float nearest = float.MaxValue;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Vector2 position;
                if (slot == initiator || !IsCoopDown(slot) || !TryCoopPosition(slot, out position)) continue;
                CoopLife life = GetCoopLife(slot);
                if (life.reason == LifeReasonMidRunWait || life.deaths <= 0 || life.revivedDeaths >= life.deaths) continue;
                float distance = (position - origin).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                selected = slot;
            }
            return selected;
        }

        private bool ExecuteCookieRevival(Vector2 origin, int initiator)
        {
            int target, death;
            try
            {
                target = FindCookieTarget(origin, initiator);
                if (target < 0) return false;
                death = GetCoopLife(target).deaths;
            }
            catch (Exception error)
            {
                // A failed position lookup cannot have spent a revival. Never catch
                // the commit here: publishing may throw after the death was consumed.
                LogBoth("Friendship Cookie target lookup failed: " + error.Message);
                return false;
            }
            return CommitCoopRevival(target, death, initiator, hostFloorCounter, CoopRevivalKind.FriendshipCookie);
        }

        public static IEnumerable<CodeInstruction> CookieRevivalTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo otherPlayer = AccessTools.Method(typeof(GameManager), "GetOtherPlayer");
            MethodInfo playerUI = AccessTools.Method(typeof(GameUIRoot), "ReenableCoopPlayerUI");
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if (instruction.Calls(otherPlayer))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CookieRevivalOtherPlayer");
                }
                else if (instruction.Calls(playerUI))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CookieRevivalPlayerUI");
                }
                yield return instruction;
            }
        }

        public static PlayerController CookieRevivalOtherPlayer(GameManager game, PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && (plugin.cookieRevivingPlayer == player || plugin.chestRevivingPlayer == player
                || plugin.bossRevivingPlayer == player)
                ? player : game.GetOtherPlayer(player);
        }

        public static void CookieRevivalPlayerUI(GameUIRoot ui, PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || (plugin.cookieRevivingPlayer != player && plugin.chestRevivingPlayer != player
                && plugin.bossRevivingPlayer != player))
            {
                ui.ReenableCoopPlayerUI(player);
                return;
            }
            ui.ammoControllers[0].GetComponent<dfPanel>().IsVisible = true;
            ui.ammoControllers[0].ToggleRenderers(true);
            ui.itemControllers[0].GetComponent<dfPanel>().IsVisible = true;
            ui.itemControllers[0].ToggleRenderers(true);
            ui.itemControllers[0].temporarilyPreventVisible = false;
        }

        private IEnumerator RunCookieRevival(PlayerController player)
        {
            IEnumerator native = null;
            try
            {
                RecoverCoopPitFall(player);
                RestoreCoopStatusLayer(player);
                player.healthHaver.IsVulnerable = false;
                Chest.ToggleCoopChests(false);
                tk2dSpriteAnimationClip clip = player.spriteAnimator.GetClipByName("chest_recover") == null
                    ? player.spriteAnimator.GetClipByName(player.UseArmorlessAnim ? "pitfall_return_armorless" : "pitfall_return")
                    : player.spriteAnimator.GetClipByName(player.UseArmorlessAnim ? "chest_recover_armorless" : "chest_recover");
                native = (IEnumerator)AccessTools.Method(typeof(PlayerController), "CoopResurrectInternal")
                    .Invoke(player, new object[] { player.transform.position, clip, false });
                while (native.MoveNext()) yield return native.Current;
                cookieRevivalLease.NativeCompleted();
                RestoreCoopPlayer(false);
                BeginLocalRecovery();
                BeginRevivalTraversalTrace();
                LogBoth("Friendship Cookie native revival completed for slot " + mySlot);
            }
            finally
            {
                cookieRevivalLease.ReleaseAfterRevival();
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
                if (player != null)
                {
                    player.ClearInputOverride("revivepause");
                    player.IsCurrentlyCoopReviving = false;
                    player.CurrentInputState = PlayerInputState.AllInput;
                    FieldInfo queuedAnim = AccessTools.Field(typeof(PlayerController), "m_handlingQueuedAnimation");
                    if (queuedAnim != null) queuedAnim.SetValue(player, false);
                    if (!cookieRevivalAborted || (!localDowned && !player.IsGhost))
                    {
                        player.ClearDeadFlags();
                        if (player.healthHaver != null) player.healthHaver.IsVulnerable = true;
                    }
                    else if (player.healthHaver != null && (player.IsGhost || player.healthHaver.IsDead))
                    {
                        player.healthHaver.IsVulnerable = false;
                    }
                }
            }
        }

        private void ClearCookieRevival()
        {
            IEnumerator revival = cookieRevivalLease.TakeForCancellation();
            if (revival == null) return;
            cookieRevivalAborted = true;
            try
            {
                StopCoroutine(revival);
                IDisposable disposable = revival as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
            finally
            {
                cookieRevivalAborted = false;
            }
        }
    }
}
