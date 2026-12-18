using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class NpcOxHeldItemRecovery
    {
        internal const byte ArmHeld = 0x40, BalloonsHeld = 0x80;
        private static readonly FieldInfo NpcOxArmPicked = typeof(RobotArmItem).GetField(
            "m_pickedUp", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo NpcOxBalloonsPicked = typeof(RobotArmBalloonsItem).GetField(
            "m_pickedUp", BindingFlags.Instance | BindingFlags.NonPublic);

        private static byte NpcOxItemFlag(PickupObject item)
        {
            if (item == null) return 0;
            return item is RobotArmItem ? ArmHeld : item is RobotArmBalloonsItem ? BalloonsHeld : (byte)0;
        }

        internal static bool IsPickedUp(PickupObject item)
        {
            return (bool)(item is RobotArmItem ? NpcOxArmPicked : NpcOxBalloonsPicked).GetValue(item);
        }

        internal static byte Capture(PlayerController player)
        {
            byte flags = 0;
            foreach (PickupObject item in player.additionalItems) flags |= NpcOxItemFlag(item);
            return flags;
        }

        internal static void Restore(PlayerController player, byte savedFlags, List<GameObject> createdObjects,
            FieldInfo giverPicked, FieldInfo giverRoom)
        {
            byte flags = (byte)(savedFlags & (ArmHeld | BalloonsHeld));
            if (flags == 0) return;
            byte held = Capture(player);
            foreach (int pickupId in new[] { GlobalItemIds.RobotArm, GlobalItemIds.RobotBalloons })
            {
                byte bit = pickupId == GlobalItemIds.RobotArm ? ArmHeld : BalloonsHeld;
                if ((flags & bit) == 0 || (held & bit) != 0) continue;
                PickupObject prefab = PickupObjectDatabase.GetById(pickupId);
                if (NpcOxItemFlag(prefab) != bit) throw new System.IO.InvalidDataException("The saved Ox item asset is unavailable.");
                GameObject created = UnityEngine.Object.Instantiate(prefab.gameObject);
                createdObjects.Add(created);
                PickupObject item = created.GetComponent<PickupObject>();
                item.enabled = false;
                (bit == ArmHeld ? NpcOxArmPicked : NpcOxBalloonsPicked).SetValue(item, true);
                item.specRigidbody.enabled = false;
                item.renderer.enabled = false;
                if (bit == ArmHeld) ((RobotArmItem)item).GetRidOfMinimapIcon();
                else ((RobotArmBalloonsItem)item).GetRidOfMinimapIcon();
                player.AcquirePuzzleItem(item);
            }
            if ((flags & BalloonsHeld) != 0)
            {
                bool attached = false;
                foreach (BalloonAttachmentDoer attachment in Resources.FindObjectsOfTypeAll<BalloonAttachmentDoer>())
                    if (attachment.AttachTarget == player) attached = true;
                if (!attached)
                {
                    RobotArmBalloonsItem balloons = (RobotArmBalloonsItem)player.additionalItems.Find(
                        item => item != null && item is RobotArmBalloonsItem);
                    GameObject created = UnityEngine.Object.Instantiate(balloons.BalloonAttachPrefab.gameObject);
                    createdObjects.Add(created);
                    created.GetComponent<BalloonAttachmentDoer>().Initialize(player);
                }
            }

            FloorScenes scenes = RecoveryScenes.Current();
            HashSet<PickupObject> owned = new HashSet<PickupObject>();
            foreach (PlayerController holder in Resources.FindObjectsOfTypeAll<PlayerController>())
                foreach (PickupObject item in holder.additionalItems) owned.Add(item);
            foreach (PickupObject item in Resources.FindObjectsOfTypeAll<PickupObject>())
            {
                if ((NpcOxItemFlag(item) & flags) == 0 || owned.Contains(item)
                    || !item.gameObject.scene.IsValid() || !scenes.Contains(item.gameObject)) continue;
                RobotArmItem arm = item as RobotArmItem;
                if (arm != null) arm.GetRidOfMinimapIcon();
                else ((RobotArmBalloonsItem)item).GetRidOfMinimapIcon();
                SpriteOutlineManager.RemoveOutlineFromSprite(item.sprite);
                item.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(item.gameObject);
            }
            foreach (BasicInteractItemGiver giver in Resources.FindObjectsOfTypeAll<BasicInteractItemGiver>())
            {
                byte bit = giver.pickupIdToGive == GlobalItemIds.RobotArm ? ArmHeld
                    : giver.pickupIdToGive == GlobalItemIds.RobotBalloons ? BalloonsHeld : (byte)0;
                if ((bit & flags) == 0 || !giver.gameObject.scene.IsValid() || !scenes.Contains(giver.gameObject)) continue;
                giverPicked.SetValue(giver, true);
                giver.enabled = false;
                RoomHandler room = giverRoom.GetValue(giver) as RoomHandler;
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
                if (!actor.gameObject.scene.IsValid() || !scenes.Contains(actor.gameObject)) continue;
                for (int index = actor.AdditionalSimpleItemDrops.Count - 1; index >= 0; index--)
                {
                    byte bit = NpcOxItemFlag(actor.AdditionalSimpleItemDrops[index]);
                    if ((bit & flags) == 0) continue;
                    actor.AdditionalSimpleItemDrops.RemoveAt(index);
                    if (bit == BalloonsHeld) balloonCarriers.Add(actor);
                }
            }
            foreach (BalloonAttachmentDoer attachment in Resources.FindObjectsOfTypeAll<BalloonAttachmentDoer>())
                if (balloonCarriers.Contains(attachment.AttachTarget))
                    UnityEngine.Object.Destroy(attachment.gameObject);
        }
    }
}
