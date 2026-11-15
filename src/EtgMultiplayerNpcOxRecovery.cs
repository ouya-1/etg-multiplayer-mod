using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte NpcOxArmHeld = 0x40, NpcOxBalloonsHeld = 0x80;
        private static readonly FieldInfo NpcOxArmPicked = typeof(RobotArmItem).GetField(
            "m_pickedUp", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo NpcOxBalloonsPicked = typeof(RobotArmBalloonsItem).GetField(
            "m_pickedUp", BindingFlags.Instance | BindingFlags.NonPublic);

        private static byte NpcOxItemFlag(PickupObject item)
        {
            if (item == null) return 0;
            return item is RobotArmItem ? NpcOxArmHeld : item is RobotArmBalloonsItem ? NpcOxBalloonsHeld : (byte)0;
        }

        private static byte CaptureNpcOxItems(PlayerController player)
        {
            byte flags = 0;
            foreach (PickupObject item in player.additionalItems) flags |= NpcOxItemFlag(item);
            return flags;
        }

        private static void RestoreNpcOxItems(ClientJournalRestore restore)
        {
            byte flags = (byte)(restore.snapshot.inventory.flags & (NpcOxArmHeld | NpcOxBalloonsHeld));
            if (flags == 0) return;
            PlayerController player = restore.player;
            byte held = CaptureNpcOxItems(player);
            foreach (int pickupId in new[] { GlobalItemIds.RobotArm, GlobalItemIds.RobotBalloons })
            {
                byte bit = pickupId == GlobalItemIds.RobotArm ? NpcOxArmHeld : NpcOxBalloonsHeld;
                if ((flags & bit) == 0 || (held & bit) != 0) continue;
                PickupObject prefab = PickupObjectDatabase.GetById(pickupId);
                RequireRecovery(NpcOxItemFlag(prefab) == bit, "The saved Ox item asset is unavailable.");
                GameObject created = UnityEngine.Object.Instantiate(prefab.gameObject);
                restore.created.Add(created);
                PickupObject item = created.GetComponent<PickupObject>();
                item.enabled = false;
                (bit == NpcOxArmHeld ? NpcOxArmPicked : NpcOxBalloonsPicked).SetValue(item, true);
                item.specRigidbody.enabled = false;
                item.renderer.enabled = false;
                if (bit == NpcOxArmHeld) ((RobotArmItem)item).GetRidOfMinimapIcon();
                else ((RobotArmBalloonsItem)item).GetRidOfMinimapIcon();
                player.AcquirePuzzleItem(item);
            }
            if ((flags & NpcOxBalloonsHeld) != 0)
            {
                bool attached = false;
                foreach (BalloonAttachmentDoer attachment in Resources.FindObjectsOfTypeAll<BalloonAttachmentDoer>())
                    if (attachment.AttachTarget == player) attached = true;
                if (!attached)
                {
                    RobotArmBalloonsItem balloons = (RobotArmBalloonsItem)player.additionalItems.Find(
                        item => item != null && item is RobotArmBalloonsItem);
                    GameObject created = UnityEngine.Object.Instantiate(balloons.BalloonAttachPrefab.gameObject);
                    restore.created.Add(created);
                    created.GetComponent<BalloonAttachmentDoer>().Initialize(player);
                }
            }

            var scene = GameManager.Instance.Dungeon.gameObject.scene;
            HashSet<PickupObject> owned = new HashSet<PickupObject>();
            foreach (PlayerController holder in Resources.FindObjectsOfTypeAll<PlayerController>())
                foreach (PickupObject item in holder.additionalItems) owned.Add(item);
            foreach (PickupObject item in Resources.FindObjectsOfTypeAll<PickupObject>())
            {
                if ((NpcOxItemFlag(item) & flags) == 0 || owned.Contains(item)
                    || !item.gameObject.scene.IsValid() || item.gameObject.scene != scene) continue;
                RobotArmItem arm = item as RobotArmItem;
                if (arm != null) arm.GetRidOfMinimapIcon();
                else ((RobotArmBalloonsItem)item).GetRidOfMinimapIcon();
                SpriteOutlineManager.RemoveOutlineFromSprite(item.sprite);
                item.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(item.gameObject);
            }
            foreach (BasicInteractItemGiver giver in Resources.FindObjectsOfTypeAll<BasicInteractItemGiver>())
            {
                byte bit = giver.pickupIdToGive == GlobalItemIds.RobotArm ? NpcOxArmHeld
                    : giver.pickupIdToGive == GlobalItemIds.RobotBalloons ? NpcOxBalloonsHeld : (byte)0;
                if ((bit & flags) == 0 || !giver.gameObject.scene.IsValid() || giver.gameObject.scene != scene) continue;
                NpcGiverPicked.SetValue(giver, true);
                giver.enabled = false;
                RoomHandler room = NpcGiverRoom.GetValue(giver) as RoomHandler;
                if (room != null) room.DeregisterInteractable(giver);
                RoomHandler.unassignedInteractableObjects.Remove(giver);
                SpriteOutlineManager.RemoveOutlineFromSprite(giver.sprite);
                if (giver.destroyThisOnAcquisition)
                {
                    giver.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(giver.gameObject);
                }
            }
            HashSet<GameActor> balloonCarriers = new HashSet<GameActor>();
            foreach (AIActor actor in Resources.FindObjectsOfTypeAll<AIActor>())
            {
                if (!actor.gameObject.scene.IsValid() || actor.gameObject.scene != scene) continue;
                for (int index = actor.AdditionalSimpleItemDrops.Count - 1; index >= 0; index--)
                {
                    byte bit = NpcOxItemFlag(actor.AdditionalSimpleItemDrops[index]);
                    if ((bit & flags) == 0) continue;
                    actor.AdditionalSimpleItemDrops.RemoveAt(index);
                    if (bit == NpcOxBalloonsHeld) balloonCarriers.Add(actor);
                }
            }
            foreach (BalloonAttachmentDoer attachment in Resources.FindObjectsOfTypeAll<BalloonAttachmentDoer>())
                if (balloonCarriers.Contains(attachment.AttachTarget))
                    UnityEngine.Object.Destroy(attachment.gameObject);
        }
    }
}
