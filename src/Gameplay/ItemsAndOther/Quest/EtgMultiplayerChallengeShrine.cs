using Dungeonator;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static bool ChallengeShrineUpdatePrefix(RoomHandler ___m_parentRoom, ref float ___m_noEnemySealTime)
        {
            return UpdateChallengeShrineRoom(___m_parentRoom, ref ___m_noEnemySealTime);
        }
    }

    internal static class ChallengeShrineSealTimer
    {
        internal static void Tick(RoomHandler room, bool occupied, ref float noEnemySealTime)
        {
            if (!occupied)
            {
                room.npcSealState = RoomHandler.NPCSealState.SealNone;
                room.UnsealRoom();
            }
            else if (!room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))
            {
                noEnemySealTime += BraveTime.DeltaTime;
                if (noEnemySealTime > 3f) room.TriggerNextReinforcementLayer();
                if (noEnemySealTime > 5f)
                {
                    room.npcSealState = RoomHandler.NPCSealState.SealNone;
                    room.UnsealRoom();
                }
            }
            else noEnemySealTime = 0f;
        }
    }
}
