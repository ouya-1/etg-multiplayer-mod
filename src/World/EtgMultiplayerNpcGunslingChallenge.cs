using Dungeonator;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly NpcGunslingTargetRoomCore npcGunslingTargetRoom = new NpcGunslingTargetRoomCore();
        private RoomHandler localNpcGunslingTarget { get { return npcGunslingTargetRoom.Current; } }
        private Dungeon gunslingNpcCacheDungeon;
        private TalkDoerLite[] gunslingNpcCache;
        private float gunslingNpcNextEmptyScanAt;

        private void ClearGunslingNpcCache()
        {
            npcGunslingTargetRoom.Clear();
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
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.npcGunslingTargetRoom.ObserveNetworkEntry(__instance);
        }

        public static bool NpcGunslingLateUpdatePrefix(CheckGunslingChallengeComplete __instance, bool ___m_success)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return !___m_success || plugin == null || !plugin.sessionStarted
                || plugin.IsGunslingCombatCleared(__instance.ChallengeRoom);
        }

        private bool IsGunslingCombatCleared(RoomHandler target)
        {
            if (target == null || target.IsSealed || target.numberOfTimedWavesOnDeck > 0) return false;
            if (!IsClient)
            {
                byte doorRevision;
                return ghostExploredRooms.Contains(target) && target.m_hasGivenReward
                    && (!remoteEntryDoorRevisions.TryGetValue(target, out doorRevision) || (doorRevision & 1) == 0)
                    && !target.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            }

            int key = NetworkRoomKey(target.area.basePosition);
            NetworkRoom state;
            if (!networkRooms.TryGetValue(key, out state) || (state.flags & 16) == 0) return false;
            if (state.clearStamp == 0 || RoomCombatPending(state)) return false;

            ClientRoomClearWitness witness;
            if (!clientRoomClearWitnesses.TryGetValue(key, out witness) || witness.live != 0) return false;
            if (witness.lastStamp != state.clearStamp && (witness.seenEnemyCount || witness.sawTerminal))
                return witness.birthAfterSequence == 0 || unchecked((int)(state.sequence - witness.birthAfterSequence)) > 0;
            if (witness.lastStamp != state.clearStamp || witness.birthAfterSequence != 0 || witness.lastClearSequence == 0) return false;
            foreach (NpcGunslingTask task in npcGunslingTasks)
                if (task.target == key && unchecked((int)(witness.cycle - task.clearCycleAtEntry)) > 0) return true;
            return false;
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

        private sealed class NpcGunslingTargetRoomCore
        {
            private RoomHandler localNpcGunslingTarget;
            internal RoomHandler Current { get { return localNpcGunslingTarget; } }

            internal void ObserveNetworkEntry(CheckGunslingChallengeComplete challenge)
            {
                if (challenge.ChallengeType == GunslingChallengeType.DAISUKE_CHALLENGES)
                    localNpcGunslingTarget = challenge.ChallengeRoom;
            }

            internal void Clear()
            {
                localNpcGunslingTarget = null;
            }
        }
    }
}
