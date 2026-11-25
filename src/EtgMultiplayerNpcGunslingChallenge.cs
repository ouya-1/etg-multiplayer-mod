using Dungeonator;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private RoomHandler localNpcGunslingTarget;

        public static void NpcGunslingChallengeEntered(CheckGunslingChallengeComplete __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted
                || __instance.ChallengeType != GunslingChallengeType.DAISUKE_CHALLENGES) return;
            plugin.localNpcGunslingTarget = __instance.ChallengeRoom;
        }

        private void AcceptNpcGunslingTarget(int targetKey)
        {
            if (targetKey == 0 || ChallengeManager.ChallengeModeType != ChallengeModeType.None) return;
            RoomHandler target = GameManager.Instance.Dungeon.data.rooms.Find(
                room => NetworkRoomKey(room.area.basePosition) == targetKey);
            if (target == null || !target.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)) return;
            foreach (TalkDoerLite npc in UnityEngine.Object.FindObjectsOfType<TalkDoerLite>())
            {
                if (npc.name != "NPC_GunslingKing" && npc.name != "NPC_GunslingKing(Clone)") continue;
                RoomHandler source = npc.GetAbsoluteParentRoom();
                RoomHandler original = source.injectionTarget;
                bool matches = original == target;
                bool originalExplored = original != null
                    && original.visibility != RoomHandler.VisibilityStatus.OBSCURED
                    && original.visibility != RoomHandler.VisibilityStatus.REOBSCURED;
                CheckNpcRoomExplored(original, ref originalExplored);
                if (!matches && original != null && originalExplored
                    && !original.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                    && source.distanceFromEntrance > original.distanceFromEntrance)
                    foreach (RoomHandler connected in source.connectedRooms)
                        if (connected != null && connected.distanceFromEntrance > source.distanceFromEntrance
                            && connected.EverHadEnemies)
                        {
                            matches = connected == target;
                            break;
                        }
                if (!matches) continue;
                ChallengeManager.ChallengeModeType = ChallengeModeType.GunslingKingTemporary;
                ChallengeManager.Instance.GunslingTargetRoom = target;
                target.IsGunslingKingChallengeRoom = true;
                challengeSnapshotTimer = 0f;
                return;
            }
        }

        partial void CheckNpcRoomExplored(RoomHandler room, ref bool explored);
    }
}
