using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo NpcGiverPicked = AccessTools.Field(typeof(BasicInteractItemGiver), "m_pickedUp");
        private static readonly FieldInfo NpcGiverRoom = AccessTools.Field(typeof(BasicInteractItemGiver), "m_room");

        private sealed class NpcInteractionTailState
        {
            internal readonly Dictionary<BasicInteractItemGiver, NpcGiverReceipt> npcGiverReceipts =
                new Dictionary<BasicInteractItemGiver, NpcGiverReceipt>();
            internal NpcGiverReceipt npcGiving;
            internal int npcInteractionErrors;
            internal float npcTalkDiagLastLogAt;
            internal int npcTalkDiagSuppressed;
        }

        private readonly NpcInteractionTailState npcInteractionTail = new NpcInteractionTailState();

        private sealed class NpcGiverReceipt
        {
            public PlayerController player;
            public Dungeon dungeon;
            public uint epoch;
            public int floor;
            public PickupObject item;
            public Gun gun;
            public bool busy, attempted, confirmed, picked, flag, deregistered;
            public bool filterSeen, rejectedBeforeNative;
        }

        private void InstallNpcInteractionHooks(Harmony harmony)
        {
            // These are local native service entries, not a remote request or payment authority.
            Type[] guarded = { typeof(ShopItemController), typeof(BasicInteractItemGiver),
                typeof(CrestDoorController), typeof(GunberMuncherController), typeof(WitchCauldronController) };
            string[] methods = { "Interact", "Interact", "Interact", "TossPlayerEquippedGun", "TossPlayerEquippedGun" };
            for (int i = 0; i < guarded.Length; i++)
            {
                MethodInfo method = AccessTools.Method(guarded[i], methods[i], new Type[] { typeof(PlayerController) });
                if (method == null) throw new MissingMemberException(guarded[i].Name, methods[i]);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcInteractionPrefix"));
            }
            if (NpcGiverPicked == null || NpcGiverRoom == null)
                throw new MissingMemberException("BasicInteractItemGiver receipt fields");
            harmony.Patch(AccessTools.Method(typeof(BasicInteractItemGiver), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcEquipmentGiverPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TestCoopMode), "OnEnter"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcOldManCoopPrefix"));
            InstallNpcTalkAdmissionHooks(harmony);
            InstallNpcResponseHooks(harmony);
            InstallNpcConversationLockHooks(harmony);
            InstallNpcModeServiceHooks(harmony);
            InstallNpcPersonalRewardHooks(harmony);
            InstallNpcBlocknerHooks(harmony);
            InstallNpcOxSourceHooks(harmony);
            InstallNpcGunslingTaskHooks(harmony);
            InstallNpcDoctorPresentationHooks(harmony);
            InstallNpcShopRecoveryHooks(harmony);
            InstallNpcWinchesterHooks(harmony);
            InstallNpcWinchesterChestRecoveryHooks(harmony);
        }

        partial void InstallNpcTalkAdmissionHooks(Harmony harmony);
        partial void InstallNpcResponseHooks(Harmony harmony);
        partial void InstallNpcConversationLockHooks(Harmony harmony);
        partial void InstallNpcModeServiceHooks(Harmony harmony);
        partial void InstallNpcPersonalRewardHooks(Harmony harmony);
        partial void InstallNpcBlocknerHooks(Harmony harmony);
        partial void InstallNpcOxSourceHooks(Harmony harmony);
        partial void InstallNpcGunslingTaskHooks(Harmony harmony);
        partial void InstallNpcDoctorPresentationHooks(Harmony harmony);
        partial void InstallNpcShopRecoveryHooks(Harmony harmony);
        partial void InstallNpcWinchesterHooks(Harmony harmony);

        private bool CanUseLocalNpc(PlayerController player)
        {
            return sessionStarted && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && !GameManager.Instance.IsLoadingLevel && player != null
                && player == GameManager.Instance.PrimaryPlayer && player.healthHaver != null
                && !player.healthHaver.IsDead && !player.IsGhost && !localDowned
                && !settlementPending && !settlementFinalized && !ClientRecoveryBlocked && !CheckpointLocalBlocked;
        }

        public static bool NpcInteractionPrefix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || plugin.CanUseLocalNpc(__0);
        }

        public static bool NpcOldManCoopPrefix(TestCoopMode __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            string ownerName = __instance.Owner.name;
            if ((ownerName != "NPC_Old_Man" && ownerName != "NPC_Old_Man(Clone)")
                || __instance.Fsm.Name != "Main" || __instance.State.Name != "Check if Coop Mode") return true;
            __instance.Fsm.Event(__instance.isTrue);
            __instance.Finish();
            return false;
        }

        public static bool NpcEquipmentGiverPrefix(BasicInteractItemGiver __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (!plugin.CanUseLocalNpc(__0)) return false;
            try { return plugin.HandleNpcEquipmentGiver(__instance, __0); }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); return false; }
        }

        private void ReportNpcInteractionError(Exception e)
        {
            if (npcInteractionTail.npcInteractionErrors++ < 8)
                try { LogBoth("NPC interaction outcome requires review: " + e); } catch { }
        }

        private static string DescribeTalkDoerForLog(TalkDoerLite talk)
        {
            if (object.ReferenceEquals(talk, null)) return "null";
            if (!(bool)talk) return "destroyed";
            string name = talk.name ?? "unnamed";
            bool active = talk.gameObject != null && talk.gameObject.activeInHierarchy;
            return name + "(active=" + active + ",state=" + talk.State
                + ",locked=" + talk.HasPlayerLocked + ",interactable=" + talk.IsInteractable
                + ",forceNon=" + talk.ForceNonInteractable + ",prevent=" + talk.PreventInteraction
                + ",talking=" + (talk.TalkingPlayer != null) + ")";
        }

        partial void LogNpcTalkAdmissionRejection(TalkDoerLite npc, PlayerController player, string reason)
        {
            try
            {
                float now = Time.unscaledTime;
                if (now - npcInteractionTail.npcTalkDiagLastLogAt < 1.0f)
                {
                    npcInteractionTail.npcTalkDiagSuppressed++;
                    return;
                }
                int suppressed = npcInteractionTail.npcTalkDiagSuppressed;
                npcInteractionTail.npcTalkDiagSuppressed = 0;
                npcInteractionTail.npcTalkDiagLastLogAt = now;
                TalkDoerLite partner = player != null ? player.TalkPartner : null;
                string suffix = suppressed > 0 ? " (+" + suppressed + " suppressed)" : "";
                LogBoth("NPC talk rejected reason=" + reason
                    + " target=" + DescribeTalkDoerForLog(npc)
                    + " partner=" + DescribeTalkDoerForLog(partner)
                    + " playerTalking=" + (player != null && player.IsTalking)
                    + suffix);
            }
            catch { }
        }

        partial void LogNpcTalkAdmissionRecovery(TalkDoerLite target, TalkDoerLite stalePartner, string reason)
        {
            try
            {
                LogBoth("NPC talk cleared stale partner reason=" + reason
                    + " stale=" + DescribeTalkDoerForLog(stalePartner)
                    + " target=" + DescribeTalkDoerForLog(target));
            }
            catch { }
        }

        private bool NpcReceiptCurrent(NpcGiverReceipt receipt, PlayerController player)
        {
            return CanUseLocalNpc(player) && receipt.player == player && receipt.epoch == sessionEpoch
                && receipt.floor == (IsClient ? myFloor : hostFloorCounter)
                && receipt.dungeon == GameManager.Instance.Dungeon;
        }

        private bool HandleNpcEquipmentGiver(BasicInteractItemGiver giver, PlayerController player)
        {
            if (giver == null) return false;
            List<BasicInteractItemGiver> destroyed = null;
            foreach (BasicInteractItemGiver old in npcInteractionTail.npcGiverReceipts.Keys)
                if (old == null)
                {
                    if (destroyed == null) destroyed = new List<BasicInteractItemGiver>();
                    destroyed.Add(old);
                }
            if (destroyed != null)
                foreach (BasicInteractItemGiver old in destroyed) npcInteractionTail.npcGiverReceipts.Remove(old);
            NpcGiverReceipt receipt;
            if (!npcInteractionTail.npcGiverReceipts.TryGetValue(giver, out receipt))
            {
                if ((bool)NpcGiverPicked.GetValue(giver)) return false;
                PickupObject prefab = PickupObjectDatabase.GetById(giver.pickupIdToGive);
                if (prefab == null) return false;
                // Consumables/additional-items have different success semantics; retain their native path.
                if (prefab.GetType().Assembly != typeof(PickupObject).Assembly
                    || (!(prefab is Gun) && !(prefab is PassiveItem) && !(prefab is PlayerItem))) return true;
                if (npcInteractionTail.npcGiverReceipts.Count >= 512)
                    throw new InvalidOperationException("NPC giver receipt capacity reached; live outcomes retained.");
                receipt = new NpcGiverReceipt { player = player, epoch = sessionEpoch,
                    floor = IsClient ? myFloor : hostFloorCounter, dungeon = GameManager.Instance.Dungeon };
                npcInteractionTail.npcGiverReceipts.Add(giver, receipt);
            }
            if (receipt.busy) return false;
            if (!NpcReceiptCurrent(receipt, player))
            {
                if (receipt.attempted || receipt.confirmed) return false;
                receipt.player = player;
                receipt.epoch = sessionEpoch;
                receipt.floor = IsClient ? myFloor : hostFloorCounter;
                receipt.dungeon = GameManager.Instance.Dungeon;
            }
            receipt.busy = true;
            try
            {
                if (!receipt.attempted)
                {
                    PickupObject prefab = PickupObjectDatabase.GetById(giver.pickupIdToGive);
                    RoomHandler room = NpcGiverRoom.GetValue(giver) as RoomHandler;
                    if (prefab == null || room == null) return false;
                    receipt.attempted = true;
                    NpcGiverReceipt previous = npcInteractionTail.npcGiving;
                    npcInteractionTail.npcGiving = receipt;
                    try
                    {
                        Gun gun = prefab as Gun;
                        if (gun != null)
                        {
                            EncounterTrackable encounter = gun.GetComponent<EncounterTrackable>();
                            if (encounter != null) encounter.HandleEncounter();
                            // Encounter callbacks can change session/player ownership before insertion.
                            if (!NpcReceiptCurrent(receipt, player) || player.inventory == null)
                            {
                                receipt.attempted = false;
                                return false;
                            }
                            // Native TryGive ignores this return value; a null result is not acquisition.
                            receipt.gun = player.inventory.AddGunToInventory(gun, true);
                            receipt.confirmed = receipt.gun != null && player.inventory.AllGuns.Contains(receipt.gun);
                            if (receipt.gun == null) receipt.attempted = false;
                        }
                        else
                        {
                            receipt.item = UnityEngine.Object.Instantiate(prefab.gameObject, Vector3.zero,
                                Quaternion.identity).GetComponent<PickupObject>();
                            PlayerItem active = receipt.item as PlayerItem;
                            if (active != null) active.ForceAsExtant = true;
                            if (!NpcReceiptCurrent(receipt, player))
                                receipt.rejectedBeforeNative = true;
                            else receipt.item.Pickup(player);
                            receipt.confirmed = NpcRewardIsInInventory(receipt);
                        }
                    }
                    finally
                    {
                        npcInteractionTail.npcGiving = previous;
                        // Pickup callbacks may throw after inserting the exact object. Never grant it twice.
                        receipt.confirmed = receipt.confirmed || NpcRewardIsInInventory(receipt);
                        if (!receipt.confirmed && receipt.rejectedBeforeNative)
                        {
                            if (receipt.item != null) UnityEngine.Object.Destroy(receipt.item.gameObject);
                            receipt.item = null;
                            receipt.attempted = receipt.filterSeen = receipt.rejectedBeforeNative = false;
                        }
                    }
                }
                if (!receipt.confirmed || !NpcReceiptCurrent(receipt, player)) return false;
                // Metadata retries never repeat the grant. Unknown native exceptions remain quarantined
                // in this object-lifetime receipt, not guessed as a rejection or an automatic refund.
                if (!receipt.picked) { NpcGiverPicked.SetValue(giver, true); receipt.picked = true; }
                if (!receipt.flag)
                {
                    if (giver.flagToSetOnAcquisition != 0)
                        GameStatsManager.Instance.SetFlag(giver.flagToSetOnAcquisition, true);
                    receipt.flag = true;
                }
                if (!receipt.deregistered)
                {
                    RoomHandler room = NpcGiverRoom.GetValue(giver) as RoomHandler;
                    if (room == null) return false;
                    room.DeregisterInteractable(giver);
                    receipt.deregistered = true;
                }
                if (giver.destroyThisOnAcquisition)
                {
                    SpriteOutlineManager.RemoveOutlineFromSprite(giver.sprite);
                    UnityEngine.Object.Destroy(giver.gameObject);
                }
                PersistClientRecovery();
                return false;
            }
            finally { receipt.busy = false; }
        }

        private static bool NpcRewardIsInInventory(NpcGiverReceipt receipt)
        {
            if (receipt.player == null) return false;
            if (receipt.gun != null)
                return receipt.player.inventory != null && receipt.player.inventory.AllGuns.Contains(receipt.gun);
            if (receipt.item == null) return false;
            PassiveItem passive = receipt.item as PassiveItem;
            PlayerItem active = receipt.item as PlayerItem;
            return (passive != null && receipt.player.passiveItems.Contains(passive))
                || (active != null && receipt.player.activeItems.Contains(active));
        }

        private bool RecordNpcPickupDecision(PickupObject pickup, bool allowed)
        {
            NpcGiverReceipt receipt = npcInteractionTail.npcGiving;
            if (receipt != null && receipt.item == pickup && !receipt.filterSeen)
            {
                receipt.filterSeen = true;
                receipt.rejectedBeforeNative = !allowed;
            }
            return allowed;
        }
    }
}
