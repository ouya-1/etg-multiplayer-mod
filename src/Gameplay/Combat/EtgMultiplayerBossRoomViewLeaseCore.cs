using System;
using Dungeonator;

namespace EtgMultiplayer
{
    internal sealed class BossRoomViewLeaseCore
    {
        private bool hostBossPitTilesBlocked;
        private IntVector2 hostBossPitTilesRoom;
        private bool bossCombatViewLeaseApplied;
        private Minimap bossIntroMinimap;
        private bool bossSavedPreventMinimap;

        internal bool PitTilesBlocked { get { return hostBossPitTilesBlocked; } }
        internal IntVector2 PitTilesRoom { get { return hostBossPitTilesRoom; } }
        internal bool CombatViewApplied { get { return bossCombatViewLeaseApplied; } }
        internal bool HasIntroMinimap { get { return bossIntroMinimap != null; } }

        internal void BlockPitTiles(IntVector2 room)
        {
            hostBossPitTilesRoom = room;
            hostBossPitTilesBlocked = true;
        }

        internal void UnblockPitTiles()
        {
            hostBossPitTilesBlocked = false;
        }

        internal void ClearBossPitTiles()
        {
            UnblockPitTiles();
            hostBossPitTilesRoom = IntVector2.Zero;
        }

        internal bool TryAcquireCombatView()
        {
            if (bossCombatViewLeaseApplied) return false;
            bossCombatViewLeaseApplied = true;
            return true;
        }

        internal bool TryReleaseCombatView()
        {
            if (!bossCombatViewLeaseApplied) return false;
            ResetCombatView();
            return true;
        }

        internal void ResetCombatView()
        {
            bossCombatViewLeaseApplied = false;
        }

        internal void BeginIntroMinimap(Minimap minimap)
        {
            bossIntroMinimap = minimap;
            if (bossIntroMinimap == null) return;
            bossSavedPreventMinimap = bossIntroMinimap.TemporarilyPreventMinimap;
            bossIntroMinimap.ToggleMinimap(false);
            bossIntroMinimap.TemporarilyPreventMinimap = true;
        }

        private void RestoreIntroMinimapFlag()
        {
            bossIntroMinimap.TemporarilyPreventMinimap = bossSavedPreventMinimap;
        }

        internal void EndIntroMinimap()
        {
            if (bossIntroMinimap != null) RestoreIntroMinimapFlag();
            bossIntroMinimap = null;
        }

        internal void AbandonIntroMinimap()
        {
            try { RestoreIntroMinimapFlag(); }
            catch (Exception) { }
            bossIntroMinimap = null;
        }
    }
}
