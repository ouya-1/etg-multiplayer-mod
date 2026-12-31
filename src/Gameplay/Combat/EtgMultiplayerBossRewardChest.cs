using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int BossRewardChestPacketSize = 50;

        public static IEnumerable<CodeInstruction> BossRewardChestTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo spawn = AccessTools.Method(typeof(Chest), "Spawn", new Type[] { typeof(Chest), typeof(IntVector2) });
            MethodInfo spawnInRoom = AccessTools.Method(typeof(Chest), "Spawn", new Type[] {
                typeof(Chest), typeof(IntVector2), typeof(RoomHandler), typeof(bool) });
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if (instruction.Calls(spawn))
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BossRewardChestSpawn");
                else if (instruction.Calls(spawnInRoom))
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BossRewardChestSpawnInRoom");
                yield return instruction;
            }
        }

        public static Chest BossRewardChestSpawn(Chest prefab, IntVector2 position)
        {
            Chest chest = Chest.Spawn(prefab, position);
            if (Instance != null) Instance.RecordBossRewardChest(prefab, chest, position.ToVector3());
            return chest;
        }

        public static Chest BossRewardChestSpawnInRoom(Chest prefab, IntVector2 position, RoomHandler room, bool forceNoMimic)
        {
            Chest chest = Chest.Spawn(prefab, position, room, forceNoMimic);
            if (Instance != null) Instance.RecordBossRewardChest(prefab, chest, position.ToVector3());
            return chest;
        }

        private void RecordBossRewardChest(Chest prefab, Chest chest, Vector3 position)
        {
            if (!sessionStarted || IsClient || chest == null) return;
            RewardManager rewards = GameManager.Instance.RewardManager;
            byte kind = 1;
            while (kind <= 7 && ShrineChestPrefab(rewards, kind) != prefab) kind++;
            if (kind > 7)
            {
                // Relax kind > 7 truncation: map custom/extended prefabs to kind=8 so BossRewardChest birth still syncs.
                kind = 8;
            }
            bool coop = (string)AccessTools.Field(typeof(Chest), "overrideOpenAnimName").GetValue(chest) == "coop_chest_open";
            bool locked = coop ? (bool)AccessTools.Field(typeof(Chest), "m_cachedLockedState").GetValue(chest) : chest.IsLocked;
            FreezeEnvironmentId(EnvironmentChest, chest);
            int id = EnvironmentId(EnvironmentChest, chest);
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentChest, position = position };
                environmentState.environmentStates[id] = state;
            }
            state.bossRewardChest = new ShrineChestResult { prefab = kind,
                lootKind = (chest.lootTable != null && chest.lootTable.lootTable == rewards.GunsLootTable) ? (byte)1 : (byte)2,
                chestType = (byte)chest.ChestType, identifier = (byte)chest.ChestIdentifier,
                flags = (ushort)((chest.IsRainbowChest ? ShrineChestResult.Rainbow : 0)
                    | (chest.IsGlitched ? ShrineChestResult.Glitch : 0)
                    | (chest.IsMimic ? ShrineChestResult.Mimic : 0)
                    | (locked ? ShrineChestResult.Locked : 0)
                    | (chest.IsLockBroken ? ShrineChestResult.LockBroken : 0)
                    | (chest.IsSealed ? ShrineChestResult.Sealed : 0)
                    | (chest.PreventFuse ? ShrineChestResult.PreventFuse : 0)),
                x = position.x, y = position.y, z = position.z };
            state.bossRewardChestSpawned = true;
            state.bossRewardChestInstance = chest;
            state.coopChest = coop;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            PublishEnvironmentState(state, EnvironmentSpawned);
        }

        private bool TryReplayBossRewardChestBirth(int id)
        {
            EnvironmentState state = environmentState.environmentStates[id];
            if (state.bossRewardChest == null || state.bossRewardChestSpawned
                || state.lastStatus == EnvironmentChestCarried) return true;
            if (ClientRecoveryEnvironmentHeld() || !EnvironmentSceneReady()) return false;
            RoomHandler room = state.position.GetAbsoluteRoom();
            if (room == null) return false;
            if (state.bossRewardChestInstance == null)
            {
                Chest found = FindChestCarrySource(id, state.position);
                state.bossRewardChestInstance = found ?? SpawnShrineChestResult(state.bossRewardChest, room);
                if (state.bossRewardChestInstance == null) return false;
                if (found == null) state.bossRewardChestInstance.RegisterChestOnMinimap(room);
            }
            Chest chest = state.bossRewardChestInstance;
            if (chest.TemporarilyUnopenable) return false;
            state.bossRewardChestSpawned = true;
            EnvironmentState major;
            int majorId = EnvironmentId(EnvironmentMajor, chest.majorBreakable);
            if (environmentState.environmentStates.TryGetValue(majorId, out major))
                DeferEnvironmentReplay(majorId, BuildEnvironmentStatePacket(major, major.lastStatus));
            return true;
        }

        private bool BossRewardChestSpawning(Chest chest)
        {
            EnvironmentState state;
            return chest != null && chest.TemporarilyUnopenable
                && environmentState.environmentStates.TryGetValue(EnvironmentId(EnvironmentChest, chest), out state)
                && state.bossRewardChest != null;
        }
    }
}
