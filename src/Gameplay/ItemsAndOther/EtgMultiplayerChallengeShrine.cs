using Dungeonator;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static bool ChallengeShrineUpdatePrefix(RoomHandler ___m_parentRoom, ref float ___m_noEnemySealTime)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.ShrineAuthorityOn()) return true;
            if (plugin.IsClient || !___m_parentRoom.IsSealed) return false;

            PlayerController local = GameManager.Instance.PrimaryPlayer;
            bool occupied = plugin.IsLivingLocalRoomOccupant(local) && local.CurrentRoom == ___m_parentRoom;
            if (!occupied)
                foreach (Peer peer in plugin.remotePlayers.Values)
                    if (plugin.ResolveRemoteRoom(peer) == ___m_parentRoom)
                    {
                        occupied = true;
                        break;
                    }

            if (!occupied)
            {
                ___m_parentRoom.npcSealState = RoomHandler.NPCSealState.SealNone;
                ___m_parentRoom.UnsealRoom();
            }
            else if (!___m_parentRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))
            {
                ___m_noEnemySealTime += BraveTime.DeltaTime;
                if (___m_noEnemySealTime > 3f) ___m_parentRoom.TriggerNextReinforcementLayer();
                if (___m_noEnemySealTime > 5f)
                {
                    ___m_parentRoom.npcSealState = RoomHandler.NPCSealState.SealNone;
                    ___m_parentRoom.UnsealRoom();
                }
            }
            else ___m_noEnemySealTime = 0f;
            return false;
        }
    }
}
