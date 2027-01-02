using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : EtgMultiplayer.ChestReconnectSnapshotFlow.IPort
    {
        private readonly EtgMultiplayerShrineChestCaptureCore shrineChestCapture = new EtgMultiplayerShrineChestCaptureCore();
        private ShrineChestResult initializingShrineChest;
        private static readonly FieldInfo ShrineChestMimicField = AccessTools.Field(typeof(Chest), "m_isMimic");
        private static readonly MethodInfo ShrineChestMimicIdle = AccessTools.Method(typeof(Chest), "MimicIdleAnimCR");

        private void InstallShrineChestHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Chest), "Spawn", new Type[] {
                typeof(Chest), typeof(Vector3), typeof(RoomHandler), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ShrineChestSpawnPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "Initialize"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ShrineChestInitializeTranspiler"));
        }

        private static Chest ShrineChestPrefab(RewardManager rewards, byte kind)
        {
            switch (kind)
            {
                case 1: return rewards.D_Chest;
                case 2: return rewards.C_Chest;
                case 3: return rewards.B_Chest;
                case 4: return rewards.A_Chest;
                case 5: return rewards.S_Chest;
                case 6: return rewards.Rainbow_Chest;
                case 7: return rewards.Synergy_Chest;
                default: return kind >= 8 ? rewards.D_Chest : null;
            }
        }

        public static void ShrineChestSpawnPrefix(Chest chestPrefab)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.shrineChestCapture.IsAuthoring) return;
            for (byte kind = 1; kind <= 7; kind++)
                if (chestPrefab == ShrineChestPrefab(GameManager.Instance.RewardManager, kind))
                {
                    plugin.shrineChestCapture.CapturePrefab(kind);
                    return;
                }
        }

        private Chest AuthorShrineChestResult(ShrineReplayEntry entry)
        {
            RewardManager rewards = GameManager.Instance.RewardManager;
            Chest chest = null;
            shrineChestCapture.Begin();
            try
            {
                switch (entry.outcome)
                {
                    case ShrineOutcome.RngChest: chest = rewards.SpawnTotallyRandomChest(entry.cell); break;
                    case ShrineOutcome.RewardChest: chest = rewards.SpawnRewardChestAt(entry.cell); break;
                    case ShrineOutcome.RoomClearChest: chest = rewards.SpawnRoomClearChestAt(entry.cell); break;
                }
            }
            finally { shrineChestCapture.FinishShrine(); }
            if (chest == null) return null;
            Vector3 position = chest.transform.position;
            entry.chestResult = new ShrineChestResult { prefab = shrineChestCapture.PrefabKind,
                lootKind = chest.lootTable.lootTable == rewards.GunsLootTable ? (byte)1 : (byte)2,
                chestType = (byte)chest.ChestType, identifier = (byte)chest.ChestIdentifier,
                flags = ChestInitializationFlags(chest),
                x = position.x, y = position.y, z = position.z, stateFlags = entry.stateFlags };
            return chest;
        }

        private Chest SpawnShrineChestResult(ShrineChestResult result, RoomHandler room)
        {
            RewardManager rewards = GameManager.Instance.RewardManager;
            initializingShrineChest = result;
            Chest chest;
            try
            {
                chest = Chest.Spawn(ShrineChestPrefab(rewards, result.prefab),
                    new Vector3(result.x, result.y, result.z), room);
            }
            finally { initializingShrineChest = null; }
            if (chest == null) return null;
            chest.ChestType = (Chest.GeneralChestType)result.chestType;
            GenericLootTable loot = result.lootKind == 1 ? rewards.GunsLootTable : rewards.ItemsLootTable;
            chest.lootTable.lootTable = loot;
            if (chest.lootTable.canDropMultipleItems && chest.lootTable.overrideItemLootTables != null
                && chest.lootTable.overrideItemLootTables.Count > 0)
                chest.lootTable.overrideItemLootTables[0] = loot;
            return chest;
        }

        private static ushort ChestInitializationFlags(Chest chest)
        {
            return (ushort)((chest.IsRainbowChest ? ShrineChestResult.Rainbow : 0)
                | (chest.IsGlitched ? ShrineChestResult.Glitch : 0)
                | (chest.IsMimic ? ShrineChestResult.Mimic : 0)
                | (chest.IsLocked ? ShrineChestResult.Locked : 0)
                | (chest.IsLockBroken ? ShrineChestResult.LockBroken : 0)
                | (chest.IsSealed ? ShrineChestResult.Sealed : 0)
                | (chest.PreventFuse ? ShrineChestResult.PreventFuse : 0));
        }

        public static bool ApplyShrineChestInitialization(Chest chest)
        {
            EtgMultiplayerPlugin plugin = Instance;
            ShrineChestResult result = plugin == null ? null : plugin.initializingShrineChest;
            if (result == null) return plugin != null && plugin.ApplyGeneratedChestInitialization(chest);
            ApplyChestInitialization(chest, (Chest.SpecialChestIdentifier)result.identifier, result.flags,
                (result.flags & ShrineChestResult.Locked) != 0);
            return true;
        }

        private static void ApplyChestInitialization(Chest chest, Chest.SpecialChestIdentifier identifier,
            ushort flags, bool visibleLock)
        {
            chest.ChestIdentifier = identifier;
            chest.IsRainbowChest = (flags & ShrineChestResult.Rainbow) != 0;
            if (chest.IsRainbowChest) chest.BecomeRainbowChest();
            if ((flags & ShrineChestResult.Glitch) != 0) chest.BecomeGlitchChest();
            bool mimic = (flags & ShrineChestResult.Mimic) != 0;
            ShrineChestMimicField.SetValue(chest, mimic);
            if (mimic && chest.gameObject.activeInHierarchy)
                chest.StartCoroutine((IEnumerator)ShrineChestMimicIdle.Invoke(chest, null));
            chest.IsLocked = (flags & ShrineChestResult.Locked) != 0;
            chest.IsLockBroken = (flags & ShrineChestResult.LockBroken) != 0;
            chest.IsSealed = (flags & ShrineChestResult.Sealed) != 0;
            chest.PreventFuse = (flags & ShrineChestResult.PreventFuse) != 0;
            if (chest.LockAnimator != null) chest.LockAnimator.renderer.enabled = visibleLock;
        }

        public static IEnumerable<CodeInstruction> ShrineChestInitializeTranspiler(
            IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            MethodInfo randomValue = AccessTools.PropertyGetter(typeof(UnityEngine.Random), "value");
            int start = code.FindIndex(delegate(CodeInstruction instruction) { return instruction.Calls(randomValue); });
            int end = code.FindLastIndex(delegate(CodeInstruction instruction) { return instruction.opcode == OpCodes.Ret; });
            if (start < 0 || end < start) throw new InvalidOperationException("Chest.Initialize random branch not found");
            Label done = generator.DefineLabel();
            code[end].labels.Add(done);
            CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
            load.labels.AddRange(code[start].labels);
            code[start].labels.Clear();
            code.InsertRange(start, new CodeInstruction[] { load,
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyShrineChestInitialization")),
                new CodeInstruction(OpCodes.Brtrue, done) });
            return code;
        }

        private void RefreshShrineChestDeliveries()
        {
            if (!TransportReady || replayedShrineOutcomes.Count == 0) return;
            List<ShrineDeliveryTarget> audience = CaptureShrineAudience();
            foreach (KeyValuePair<ShrineTransactionKey, ShrineReplayEntry> pair in replayedShrineOutcomes)
            {
                ShrineReplayEntry entry = pair.Value;
                if (!entry.done || entry.chestResult == null) continue;
                ShrineDelivery delivery;
                if (!shrineDeliveries.TryGetValue(pair.Key, out delivery)) continue;
                if (delivery.outcome == null || delivery.outcome.Length != ShrineRules.ChestResultSize)
                {
                    delivery.outcome = ShrineRules.BuildChestResult(ProtocolRevision, (byte)entry.key.slot,
                        entry.shrineId, entry.txn, entry.cell.x, entry.cell.y, entry.outcome,
                        entry.key.binding, entry.chestResult);
                    delivery.lease = CaptureShrineLease(null);
                    foreach (ShrineDeliveryTarget target in delivery.targets) target.due = Time.unscaledTime;
                }
                foreach (ShrineDeliveryTarget target in audience)
                {
                    bool original = delivery.targets.Exists(delegate(ShrineDeliveryTarget old) {
                        return old.slot == target.slot && ShrineDeliveryTargetCurrent(old);
                    });
                    if (original) continue;
                    bool present = entry.chestTargets.Exists(delegate(ShrineDeliveryTarget old) {
                        return old.slot == target.slot && old.binding == target.binding
                            && old.generation == target.generation && ShrineDeliveryTargetCurrent(old);
                    });
                    if (!present)
                        entry.chestTargets.Add(new ShrineDeliveryTarget { peer = target.peer, identity = target.identity,
                            handle = target.handle, identityHandle = target.identityHandle, slot = target.slot,
                            binding = target.binding, generation = target.generation, identityGeneration = target.identityGeneration,
                            participant = target.participant, due = target.due, lastAttempt = target.lastAttempt });
                }
                entry.chestTargets.RemoveAll(delegate(ShrineDeliveryTarget target) { return !ShrineDeliveryTargetCurrent(target); });
                foreach (ShrineDeliveryTarget target in entry.chestTargets)
                {
                    if (!shrineDispatch.HasDeliveryBudget) return;
                    if (target.peer.recoveryRequired || target.peer.transportRecoveryPending) continue;
                    float now = Time.unscaledTime;
                    if (now < target.lastAttempt) target.due = now;
                    if (now < target.due) continue;
                    if (!shrineDispatch.TrySpendDelivery()) return;
                    target.lastAttempt = now;
                    target.due = now + ShrineRequestRetryInterval;
                    if (TrySendWorldPacketToPeer(delivery.outcome, target.handle) == SendResult.Sent)
                    {
                        target.due = now + ShrineStateRepeatSeconds;
                        shrineDispatch.RecordRelay();
                    }
                }
            }
        }

        // CacheCensus reads these four dictionaries directly from this named per-plugin holder.
        private sealed class CompatChestReconnectTailState
        {
            internal readonly Dictionary<int, EtgMultiplayer.ChestReconnectSnapshotFlow.HostChestReconnectRecord> hostChestReconnectRecords =
                new Dictionary<int, EtgMultiplayer.ChestReconnectSnapshotFlow.HostChestReconnectRecord>();
            internal readonly Dictionary<Chest, int> hostChestReconnectIdByInstance =
                new Dictionary<Chest, int>();
            internal readonly Dictionary<int, EtgMultiplayer.ChestReconnectSnapshotFlow.ClientChestReconnectState> clientChestReconnectStates =
                new Dictionary<int, EtgMultiplayer.ChestReconnectSnapshotFlow.ClientChestReconnectState>();
            internal float compatChestReconnectClientRetryTimer;
            internal readonly Dictionary<PeerHandle, float> compatChestReconnectHostBurstRemaining =
                new Dictionary<PeerHandle, float>();
            internal float compatChestReconnectHostBurstTimer;
        }
        private readonly CompatChestReconnectTailState compatChestReconnectTailState = new CompatChestReconnectTailState();

        Dictionary<int, EtgMultiplayer.ChestReconnectSnapshotFlow.HostChestReconnectRecord> EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.Hosts { get { return compatChestReconnectTailState.hostChestReconnectRecords; } }
        Dictionary<Chest, int> EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.InstanceIds { get { return compatChestReconnectTailState.hostChestReconnectIdByInstance; } }
        Dictionary<int, EtgMultiplayer.ChestReconnectSnapshotFlow.ClientChestReconnectState> EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.Clients { get { return compatChestReconnectTailState.clientChestReconnectStates; } }
        Dictionary<PeerHandle, float> EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.Bursts { get { return compatChestReconnectTailState.compatChestReconnectHostBurstRemaining; } }
        float EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.ClientRetry
        {
            get { return compatChestReconnectTailState.compatChestReconnectClientRetryTimer; }
            set { compatChestReconnectTailState.compatChestReconnectClientRetryTimer = value; }
        }
        float EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.HostRetry
        {
            get { return compatChestReconnectTailState.compatChestReconnectHostBurstTimer; }
            set { compatChestReconnectTailState.compatChestReconnectHostBurstTimer = value; }
        }

        bool EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.IsClient { get { return IsClient; } }
        bool EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.Hosting { get { return hosting; } }
        bool EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.SessionStarted { get { return sessionStarted; } }
        uint EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.Epoch { get { return sessionEpoch; } }
        int EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.HostFloor { get { return hostFloorCounter; } }
        int EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.ClientFloor { get { return myFloor; } }
        int EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.RoomKey(RoomHandler room) { return NetworkRoomKey(room.area.basePosition); }
        void EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.FreezeId(Chest chest) { FreezeEnvironmentId(EnvironmentChest, chest); }
        int EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.ChestId(Chest chest) { return EnvironmentId(EnvironmentChest, chest); }
        bool EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.HasFinitePosition(Vector3 position) { return IsFinite(position.x) && IsFinite(position.y); }
        void EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.Send(byte[] packet, PeerHandle target) { SendWorldPacket(packet, target); }
        Chest EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.FindChest(int id, float x, float y)
        {
            return FindTruthChest(id) ?? FindChestCarrySource(id, new Vector2(x, y));
        }
        bool EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.IsCoopChest(int id)
        {
            EnvironmentState value;
            return environmentState.environmentStates.TryGetValue(id, out value) && value.coopChest;
        }
        ChestEnd EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.CurrentEnd(Chest chest, int id) { return CurrentChestEnd(chest, id); }
        ChestTerminalView EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.View(Chest chest) { return ChestView(chest); }
        bool EtgMultiplayer.ChestReconnectSnapshotFlow.IPort.TrackOpened(Chest chest) { return TrackChestEnd(chest, ChestEnd.Opened, chest.openAnimName, false); }

        internal bool TrackHostCompatChestForReconnect(Chest chest, string key)
        {
            return EtgMultiplayer.ChestReconnectSnapshotFlow.TrackHost(this, chest, key);
        }

        internal bool NotifyCompatChestReconnectOpenChanged(int chestId, bool isOpen)
        {
            return EtgMultiplayer.ChestReconnectSnapshotFlow.NotifyOpenChanged(this, chestId, isOpen);
        }

        private void ReplayCompatChestReconnectSnapshotsTo(PeerHandle target)
        {
            EtgMultiplayer.ChestReconnectSnapshotFlow.ReplayTo(this, target);
        }

        private void TickCompatChestReconnect(float dt)
        {
            EtgMultiplayer.ChestReconnectSnapshotFlow.Tick(this, dt);
        }

        internal bool HandleCompatChestReconnectSnapshot(byte[] packet)
        {
            return EtgMultiplayer.ChestReconnectSnapshotFlow.Receive(this, packet);
        }

        internal void ClearCompatChestReconnectState()
        {
            EtgMultiplayer.ChestReconnectSnapshotFlow.Clear(this);
        }
    }
}
