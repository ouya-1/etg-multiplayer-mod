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
        private sealed class AdrenalineRoomState
        {
            public uint Generation;
            public DodgeRollGameSpeedChallengeModifier Modifier;
            public float Gain, Cap;
            public float Multiplier = 1f;
            public uint LocalAttempts;
            public readonly Dictionary<uint, uint> RemoteAttempts = new Dictionary<uint, uint>();
        }

        private readonly Dictionary<int, AdrenalineRoomState> adrenalineRooms =
            new Dictionary<int, AdrenalineRoomState>();
        private readonly Dictionary<int, AdrenalineAttempt> localAdrenalineAttempts =
            new Dictionary<int, AdrenalineAttempt>();
        private readonly List<int> finishedAdrenalineRooms = new List<int>();
        private GameObject adrenalineMirrorSource;
        private uint adrenalineSnapshotSequence, adrenalineReceivedSequence;
        private float adrenalineBroadcastTimer;
        private bool adrenalineRoomsChanged;

        private void InstallNetworkAdrenalineHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(DodgeRollGameSpeedChallengeModifier), "OnDodgeRoll"),
                prefix: new HarmonyMethod(hooks, "NetworkAdrenalineRollPrefix"));
            harmony.Patch(AccessTools.Method(typeof(DodgeRollGameSpeedChallengeModifier), "OnDestroy"),
                transpiler: new HarmonyMethod(hooks, "NetworkAdrenalineDestroyTranspiler"));
        }

        private AdrenalineRoomState AdrenalineRoomFor(ChallengeRoomGroup group)
        {
            DodgeRollGameSpeedChallengeModifier modifier = null;
            foreach (ChallengeModifier challenge in group.Manager.ActiveChallenges)
            {
                modifier = challenge as DodgeRollGameSpeedChallengeModifier;
                if (modifier != null) break;
            }
            if (modifier == null) return null;
            int key = NetworkRoomKey(group.Room.area.basePosition);
            AdrenalineRoomState state;
            if (!adrenalineRooms.TryGetValue(key, out state) || state.Generation != group.Generation
                || !object.ReferenceEquals(state.Modifier, modifier))
            {
                bool boss = group.Room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
                state = new AdrenalineRoomState {
                    Generation = group.Generation, Modifier = modifier,
                    Gain = boss ? modifier.BossSpeedGain : modifier.SpeedGain,
                    Cap = boss ? modifier.BossSpeedMax : modifier.SpeedMax
                };
                adrenalineRooms[key] = state;
                adrenalineRoomsChanged = true;
            }
            return state;
        }

        public static bool NetworkAdrenalineRollPrefix(DodgeRollGameSpeedChallengeModifier __instance,
            PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null || !group.LocalActive || __0.CurrentRoom != group.Room) return false;
            int key = NetworkRoomKey(group.Room.area.basePosition);
            AdrenalineAttempt attempt;
            if (!plugin.localAdrenalineAttempts.TryGetValue(key, out attempt)
                || attempt.Generation != group.Generation)
                attempt = new AdrenalineAttempt { RoomKey = key, Generation = group.Generation };
            attempt.Sequence++;
            plugin.localAdrenalineAttempts[key] = attempt;
            if (plugin.IsClient)
                plugin.SendWorldPacket(AdrenalineWire.BuildAttempt(ProtocolRevision, (byte)plugin.mySlot, attempt),
                    plugin.manualPeer);
            else
            {
                AdrenalineRoomState state = plugin.AdrenalineRoomFor(group);
                uint count = attempt.Sequence - state.LocalAttempts;
                state.LocalAttempts = attempt.Sequence;
                plugin.AdvanceAdrenaline(state, count);
            }
            return false;
        }

        private void AdvanceAdrenaline(AdrenalineRoomState state, uint count)
        {
            state.Multiplier = Mathf.Clamp(state.Multiplier + state.Gain * 0.01f * count, 1f, state.Cap);
            BroadcastAdrenalineSnapshot();
        }

        private void HandleClientAdrenalinePacket(byte[] packet, PeerHandle source)
        {
            if (packet[6] != AdrenalineWire.AttemptKind) return;
            AdrenalineAttempt attempt = AdrenalineWire.ReadAttempt(packet);
            Peer peer = peers[source];
            Peer player;
            ChallengeRoomGroup group;
            if (!remotePlayers.TryGetValue(peer.assignedSlot, out player)
                || !challengeRoomGroups.TryGetValue(attempt.RoomKey, out group)
                || group.Generation != attempt.Generation || ResolveRemoteRoom(player) != group.Room) return;
            AdrenalineRoomState state = AdrenalineRoomFor(group);
            if (state == null) return;
            uint previous;
            state.RemoteAttempts.TryGetValue(peer.originBinding, out previous);
            if (attempt.Sequence <= previous) return;
            state.RemoteAttempts[peer.originBinding] = attempt.Sequence;
            AdvanceAdrenaline(state, attempt.Sequence - previous);
        }

        private void HandleAdrenalinePacket(byte[] packet)
        {
            if (packet[6] != AdrenalineWire.SnapshotKind) return;
            AdrenalineSnapshot snapshot = AdrenalineWire.ReadSnapshot(packet);
            if (snapshot.Sequence <= adrenalineReceivedSequence) return;
            adrenalineReceivedSequence = snapshot.Sequence;
            ApplyAdrenalineMirror(snapshot.RoomCount, snapshot.Multiplier);
        }

        private void BroadcastAdrenalineSnapshot()
        {
            float multiplier = 1f;
            foreach (AdrenalineRoomState state in adrenalineRooms.Values) multiplier *= state.Multiplier;
            ApplyAdrenalineMirror(adrenalineRooms.Count, multiplier);
            BroadcastWorldPacket(AdrenalineWire.BuildSnapshot(ProtocolRevision, new AdrenalineSnapshot {
                Sequence = ++adrenalineSnapshotSequence,
                RoomCount = adrenalineRooms.Count, Multiplier = multiplier
            }));
            adrenalineRoomsChanged = false;
            adrenalineBroadcastTimer = 0.35f;
        }

        private void ApplyAdrenalineMirror(int roomCount, float multiplier)
        {
            if (roomCount == 0)
            {
                if (adrenalineMirrorSource != null) BraveTime.ClearMultiplier(adrenalineMirrorSource);
                return;
            }
            if (adrenalineMirrorSource == null) adrenalineMirrorSource = new GameObject("EtgmAdrenalineClock");
            BraveTime.SetTimeScaleMultiplier(multiplier, adrenalineMirrorSource);
        }

        private void TickNetworkAdrenaline(float dt)
        {
            if (!sessionStarted) return;
            adrenalineBroadcastTimer -= dt;
            if (IsClient)
            {
                if (adrenalineBroadcastTimer > 0f) return;
                foreach (AdrenalineAttempt attempt in localAdrenalineAttempts.Values)
                {
                    ChallengeRoomGroup group;
                    if (challengeRoomGroups.TryGetValue(attempt.RoomKey, out group)
                        && group.Generation == attempt.Generation && group.LocalActive)
                        SendWorldPacket(AdrenalineWire.BuildAttempt(ProtocolRevision, (byte)mySlot, attempt),
                            manualPeer);
                }
                adrenalineBroadcastTimer = 0.35f;
                return;
            }
            finishedAdrenalineRooms.Clear();
            foreach (KeyValuePair<int, AdrenalineRoomState> pair in adrenalineRooms)
            {
                ChallengeRoomGroup group;
                if (!challengeRoomGroups.TryGetValue(pair.Key, out group)
                    || group.Generation != pair.Value.Generation
                    || !group.Manager.ActiveChallenges.Contains(pair.Value.Modifier))
                    finishedAdrenalineRooms.Add(pair.Key);
            }
            foreach (int key in finishedAdrenalineRooms)
            {
                adrenalineRooms.Remove(key);
                adrenalineRoomsChanged = true;
            }
            foreach (ChallengeRoomGroup group in challengeRoomGroups.Values) AdrenalineRoomFor(group);
            if (adrenalineRoomsChanged || adrenalineBroadcastTimer <= 0f) BroadcastAdrenalineSnapshot();
        }

        public static IEnumerable<CodeInstruction> NetworkAdrenalineDestroyTranspiler(
            IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo clear = AccessTools.Method(typeof(BraveTime), "ClearMultiplier");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                "NetworkAdrenalineClearOriginalSource");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call && object.Equals(instruction.operand, clear))
                    instruction.operand = replacement;
                yield return instruction;
            }
        }

        public static void NetworkAdrenalineClearOriginalSource(GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) BraveTime.ClearMultiplier(source);
        }

        private void ClearNetworkAdrenaline()
        {
            adrenalineRooms.Clear();
            localAdrenalineAttempts.Clear();
            finishedAdrenalineRooms.Clear();
            adrenalineSnapshotSequence = 0;
            adrenalineReceivedSequence = 0;
            adrenalineBroadcastTimer = 0f;
            adrenalineRoomsChanged = false;
            if (adrenalineMirrorSource == null) return;
            BraveTime.ClearMultiplier(adrenalineMirrorSource);
            UnityEngine.Object.Destroy(adrenalineMirrorSource);
            adrenalineMirrorSource = null;
        }
    }
}
