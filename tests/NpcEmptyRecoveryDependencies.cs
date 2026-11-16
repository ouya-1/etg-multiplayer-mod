using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcShopRecovery { public object personal; }
        private sealed class NpcWinchesterGame { }
        private int npcShopPurchasing;
        private bool npcWinchesterRewardAdvancing;
        private uint gunSoulCompletedSequence, gunSoulWorldOnlineStartSequence;

        private static GunSoulRecovery CaptureGunSoulRecovery(PlayerController player, uint sequence)
        {
            if (sequence != 0) throw new NotSupportedException("Gun Soul is outside this NPC fixture.");
            return new GunSoulRecovery();
        }
        private static uint CaptureGunSoulPersonalSequence() { return 0; }
        private static void RestoreGunSoulPersonalSequence(uint sequence)
        {
            if (sequence != 0) throw new NotSupportedException("Gun Soul is outside this NPC fixture.");
        }
        private static void RequireEmptyGunSoul(GunSoulRecovery saved)
        {
            if (saved != null && (saved.waiting || saved.hollow || saved.bonfirePending
                || saved.pendingCursedMaximum != 0 || saved.cursedMaximum != 0f
                || saved.bonfireSequence != 0 || saved.personalSequence != 0 || saved.lastBonfire != -1
                || saved.piles.Count != 0 || saved.bonfires.Count != 0 || saved.bonfiredRooms.Count != 0))
                throw new NotSupportedException("Gun Soul is outside this NPC fixture.");
        }
        private static void RestoreGunSoulRecoveryAppearance(PlayerController player, GunSoulRecovery saved)
        {
            RequireEmptyGunSoul(saved);
        }
        private static void QueueGunSoulRecoveryWorld(GunSoulRecovery saved, int floor, PlayerController player)
        {
            RequireEmptyGunSoul(saved);
        }
        private static NpcShopRecovery CaptureNpcShopRecovery(PlayerController player) { return null; }
        private static void WriteNpcShopRecovery(BinaryWriter writer, NpcShopRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("Shop recovery is outside this NPC fixture.");
            writer.Write(false);
        }
        private static NpcShopRecovery ReadNpcShopRecovery(BinaryReader reader)
        {
            if (reader.ReadByte() != 0) throw new NotSupportedException("Shop recovery is outside this NPC fixture.");
            return null;
        }
        private static void RestoreNpcShopPersonal(PlayerController player, object saved)
        {
            if (saved != null) throw new NotSupportedException("Shop recovery is outside this NPC fixture.");
        }
        private static void RestoreNpcShopRecovery(ClientJournalRestore restore)
        {
            if (restore.snapshot.shop != null) throw new NotSupportedException("Shop recovery is outside this NPC fixture.");
        }
        private static void CancelNpcShopRecovery(ClientJournalRestore restore)
        {
            if (restore.snapshot.shop != null) throw new NotSupportedException("Shop recovery is outside this NPC fixture.");
        }
        private static List<NpcWinchesterGame> CaptureNpcWinchesterGames(PlayerController player)
        { return new List<NpcWinchesterGame>(); }
        private static void WriteNpcWinchesterGames(BinaryWriter writer, List<NpcWinchesterGame> games)
        {
            if (games.Count != 0) throw new NotSupportedException("Winchester is outside this NPC fixture.");
            writer.Write(0x574e4332); writer.Write(0);
        }
        private static List<NpcWinchesterGame> ReadNpcWinchesterGames(BinaryReader reader, RecoveryInventory inventory)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return new List<NpcWinchesterGame>();
            if (reader.ReadInt32() != 0x574e4332 || reader.ReadInt32() != 0)
                throw new NotSupportedException("Winchester is outside this NPC fixture.");
            return new List<NpcWinchesterGame>();
        }
        private static void RestoreNpcWinchesterGames(ClientJournalRestore restore)
        {
            if (restore.snapshot.npcWinchesterGames.Count != 0)
                throw new NotSupportedException("Winchester is outside this NPC fixture.");
        }
        private static void CleanupNpcWinchesterRestore(ClientJournalRestore restore)
        {
            if (restore.snapshot.npcWinchesterGames.Count != 0)
                throw new NotSupportedException("Winchester is outside this NPC fixture.");
        }
    }
}
