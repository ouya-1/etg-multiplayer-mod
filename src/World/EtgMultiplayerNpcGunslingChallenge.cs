using Dungeonator;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private RoomHandler localNpcGunslingTarget;
        private Dungeon gunslingNpcCacheDungeon;
        private TalkDoerLite[] gunslingNpcCache;
        private float gunslingNpcNextEmptyScanAt;

        private void ClearGunslingNpcCache()
        {
            localNpcGunslingTarget = null;
            gunslingNpcCacheDungeon = null;
            gunslingNpcCache = null;
            gunslingNpcNextEmptyScanAt = 0f;
        }

        private static bool HasAliveGunslingNpc(TalkDoerLite[] cache)
        {
            if (cache == null) return false;
            for (int i = 0; i < cache.Length; i++)
                if (cache[i] != null) return true;
            return false;
        }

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
            Dungeon dungeon = GameManager.Instance.Dungeon;
            RoomHandler target = null;
            System.Collections.Generic.List<RoomHandler> rooms = dungeon.data.rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomHandler room = rooms[i];
                if (room != null && NetworkRoomKey(room.area.basePosition) == targetKey)
                {
                    target = room;
                    break;
                }
            }
            if (target == null || !target.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)) return;
            if (!object.ReferenceEquals(gunslingNpcCacheDungeon, dungeon)
                || gunslingNpcCache == null
                || (!HasAliveGunslingNpc(gunslingNpcCache)
                    && (Time.realtimeSinceStartup == 0f || Time.realtimeSinceStartup >= gunslingNpcNextEmptyScanAt)))
            {
                TalkDoerLite[] all = UnityEngine.Object.FindObjectsOfType<TalkDoerLite>();
                System.Collections.Generic.List<TalkDoerLite> filtered =
                    new System.Collections.Generic.List<TalkDoerLite>(4);
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        TalkDoerLite candidate = all[i];
                        if (candidate == null) continue;
                        if (candidate.name == "NPC_GunslingKing" || candidate.name == "NPC_GunslingKing(Clone)")
                            filtered.Add(candidate);
                    }
                }
                gunslingNpcCache = filtered.ToArray();
                gunslingNpcCacheDungeon = dungeon;
                gunslingNpcNextEmptyScanAt = Time.realtimeSinceStartup + 5f;
            }
            for (int i = 0; i < gunslingNpcCache.Length; i++)
            {
                TalkDoerLite npc = gunslingNpcCache[i];
                if (npc == null) continue;
                RoomHandler source = npc.GetAbsoluteParentRoom();
                if (source == null) continue;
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
                challengeClock.RequestSnapshot();
                return;
            }
        }

        partial void CheckNpcRoomExplored(RoomHandler room, ref bool explored);
    }
}
