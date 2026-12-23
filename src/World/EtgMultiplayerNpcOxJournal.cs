using System.IO;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class OxRecoveryJournalRules
    {
        internal static void Write(BinaryWriter writer, NpcOxProgress progress)
        {
            writer.Write(NpcOxSourceWire.JournalTag);
            writer.Write(progress != null);
            if (progress != null) NpcOxSourceWire.WriteProgress(writer, progress, true);
        }

        internal static NpcOxProgress Read(BinaryReader reader)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return null;
            if (reader.ReadInt32() != NpcOxSourceWire.JournalTag) throw new InvalidDataException("Unexpected Ox journal segment.");
            byte present = reader.ReadByte();
            if (present > 1) throw new InvalidDataException("Invalid Ox journal presence.");
            if (present == 0) return null;
            NpcOxProgress progress = NpcOxSourceWire.ReadProgress(reader, true);
            if (!NpcOxSourceWire.Valid(progress)) throw new InvalidDataException("Invalid Ox journal progress.");
            return progress;
        }

        internal static void ApplyPersonalProgress(byte stage, byte flags)
        {
            GameStatsManager stats = GameStatsManager.Instance;
            stats.CurrentRobotArmFloor = Mathf.Min(Mathf.Clamp(stats.CurrentRobotArmFloor, 0, 5), stage);
            if ((flags & NpcOxSourceWire.Seen) != 0) stats.m_flags.Add(GungeonFlags.META_SHOP_EVER_SEEN_ROBOT_ARM);
            if ((flags & NpcOxSourceWire.Delivered) != 0) stats.m_flags.Add(GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM);
            if ((flags & NpcOxSourceWire.Rewarded) != 0) stats.m_flags.Add(GungeonFlags.META_SHOP_RECEIVED_ROBOT_ARM_REWARD);
        }

        internal static void ConsumeCompletedItems(byte flags)
        {
            if ((flags & (NpcOxSourceWire.Completed | NpcOxSourceWire.Delivered | NpcOxSourceWire.Rewarded)) != 0)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (player != null)
                {
                    foreach (PickupObject item in new List<PickupObject>(player.additionalItems))
                        if (item != null && (item is RobotArmItem || item is RobotArmBalloonsItem)) player.UsePuzzleItem(item);
                    foreach (BalloonAttachmentDoer attachment in Resources.FindObjectsOfTypeAll<BalloonAttachmentDoer>())
                        if (attachment.AttachTarget == player) UnityEngine.Object.Destroy(attachment.gameObject);
                }
            }
        }

        internal static void RetireTakenSources(FloorScenes scenes, byte taken, FieldInfo giverPicked, FieldInfo giverRoom)
        {
            HashSet<PickupObject> held = new HashSet<PickupObject>();
            foreach (PlayerController player in Resources.FindObjectsOfTypeAll<PlayerController>())
                foreach (PickupObject item in player.additionalItems) held.Add(item);
            foreach (PickupObject item in Resources.FindObjectsOfTypeAll<PickupObject>())
            {
                byte bit = item is RobotArmItem ? (byte)1 : item is RobotArmBalloonsItem ? (byte)2 : (byte)0;
                if ((taken & bit) == 0 || held.Contains(item)
                    || !item.gameObject.scene.IsValid() || !scenes.Contains(item.gameObject)) continue;
                if (item is RobotArmItem) ((RobotArmItem)item).GetRidOfMinimapIcon();
                else ((RobotArmBalloonsItem)item).GetRidOfMinimapIcon();
                item.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(item.gameObject);
            }
            foreach (BasicInteractItemGiver giver in Resources.FindObjectsOfTypeAll<BasicInteractItemGiver>())
            {
                if ((taken & 1) == 0 || giver.pickupIdToGive != GlobalItemIds.RobotArm
                    || !giver.gameObject.scene.IsValid() || !scenes.Contains(giver.gameObject)) continue;
                giverPicked.SetValue(giver, true);
                RoomHandler room = giverRoom.GetValue(giver) as RoomHandler;
                if (room != null) room.DeregisterInteractable(giver);
                RoomHandler.unassignedInteractableObjects.Remove(giver);
                giver.enabled = false;
                giver.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(giver.gameObject);
            }
        }
    }
}
