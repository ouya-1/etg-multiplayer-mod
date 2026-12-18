using System.IO;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private NpcOxProgress CaptureNpcOxProgress()
        {
            RefreshNpcOxProgress();
            npcOxRecovery.ObserveSourceLoss(npcOxSourcesTail);
            return npcOxRecovery.Capture();
        }

        private static void WriteNpcOxProgress(BinaryWriter writer, NpcOxProgress progress)
        {
            writer.Write(NpcOxSourceWire.JournalTag);
            writer.Write(progress != null);
            if (progress != null) NpcOxSourceWire.WriteProgress(writer, progress, true);
        }

        private static NpcOxProgress ReadNpcOxProgress(BinaryReader reader)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return null;
            RequireRecovery(reader.ReadInt32() == NpcOxSourceWire.JournalTag, "Unexpected Ox journal segment.");
            byte present = reader.ReadByte();
            RequireRecovery(present <= 1, "Invalid Ox journal presence.");
            if (present == 0) return null;
            NpcOxProgress progress = NpcOxSourceWire.ReadProgress(reader, true);
            RequireRecovery(NpcOxSourceWire.Valid(progress), "Invalid Ox journal progress.");
            return progress;
        }

        private void PrepareNpcOxRecovery(ClientRecoveryJournal journal)
        {
            if (journal.ox == null) return;
            ApplyNpcOxPersonalProgress(journal.ox.Stage, journal.ox.Flags);
            if (journal.floor != myFloor) return;
            npcOxRecovery.PrepareSameFloor(journal.ox);
            RefreshNpcOxProgress();
        }

        private static void ApplyNpcOxPersonalProgress(byte stage, byte flags)
        {
            GameStatsManager stats = GameStatsManager.Instance;
            stats.CurrentRobotArmFloor = Mathf.Min(Mathf.Clamp(stats.CurrentRobotArmFloor, 0, 5), stage);
            if ((flags & NpcOxSourceWire.Seen) != 0) stats.m_flags.Add(GungeonFlags.META_SHOP_EVER_SEEN_ROBOT_ARM);
            if ((flags & NpcOxSourceWire.Delivered) != 0) stats.m_flags.Add(GungeonFlags.META_SHOP_DELIVERED_ROBOT_ARM);
            if ((flags & NpcOxSourceWire.Rewarded) != 0) stats.m_flags.Add(GungeonFlags.META_SHOP_RECEIVED_ROBOT_ARM_REWARD);
        }

        private void RestoreNpcOxSources(ClientJournalRestore restore)
        {
            if (restore.snapshot.ox != null) PrepareNpcOxRecovery(restore.snapshot);
            else RefreshNpcOxProgress();
            npcOxRecovery.RestoreHeldItems(NpcOxHeldItemRecovery.Capture(restore.player));
            RetireNpcOxTakenSources();
            npcOxRecovery.ScheduleReport();
        }

        private void RetireNpcOxTakenSources()
        {
            FloorScenes scenes = RecoveryScenes.Current();
            if ((npcOxRecovery.Flags & (NpcOxSourceWire.Completed | NpcOxSourceWire.Delivered | NpcOxSourceWire.Rewarded)) != 0)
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
            HashSet<PickupObject> held = new HashSet<PickupObject>();
            foreach (PlayerController player in Resources.FindObjectsOfTypeAll<PlayerController>())
                foreach (PickupObject item in player.additionalItems) held.Add(item);
            foreach (PickupObject item in Resources.FindObjectsOfTypeAll<PickupObject>())
            {
                byte bit = item is RobotArmItem ? (byte)1 : item is RobotArmBalloonsItem ? (byte)2 : (byte)0;
                if ((npcOxRecovery.Taken & bit) == 0 || held.Contains(item)
                    || !item.gameObject.scene.IsValid() || !scenes.Contains(item.gameObject)) continue;
                if (item is RobotArmItem) ((RobotArmItem)item).GetRidOfMinimapIcon();
                else ((RobotArmBalloonsItem)item).GetRidOfMinimapIcon();
                item.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(item.gameObject);
            }
            foreach (BasicInteractItemGiver giver in Resources.FindObjectsOfTypeAll<BasicInteractItemGiver>())
            {
                if ((npcOxRecovery.Taken & 1) == 0 || giver.pickupIdToGive != GlobalItemIds.RobotArm
                    || !giver.gameObject.scene.IsValid() || !scenes.Contains(giver.gameObject)) continue;
                NpcGiverPicked.SetValue(giver, true);
                RoomHandler room = NpcGiverRoom.GetValue(giver) as RoomHandler;
                if (room != null) room.DeregisterInteractable(giver);
                RoomHandler.unassignedInteractableObjects.Remove(giver);
                giver.enabled = false;
                giver.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(giver.gameObject);
            }
        }
    }
}
