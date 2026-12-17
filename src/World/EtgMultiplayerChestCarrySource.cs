using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnvironmentChestCarried = 7;
        private uint chestCarryRequestCounter;
        private readonly Dictionary<int, TransactionLedger> chestCarryLedgers = new Dictionary<int, TransactionLedger>();

        private void SubmitChestCarrySource(ChestTeleporterItem item, PlayerController player)
        {
            if (player == null || player.CurrentRoom == null) return;
            Chest source = player.CurrentRoom.GetNearestInteractable(player.CenterPosition, 1f, player) as Chest;
            if (source == null || source.IsOpen || source.GetAbsoluteParentRoom() != player.CurrentRoom) return;
            if (IsNpcPersonalReward(source))
            {
                if (NpcPersonalSource(source).variantRequest != 0) return;
                ChestCarryChestos(item).Add(new NpcPersonalChestData(source));
                RetireChestCarrySource(source, item);
                return;
            }
            int sourceId = EnvironmentId(EnvironmentChest, source);
            if (sourceId <= 0 || IsChestCarrySourceTerminal(sourceId)) return;
            foreach (PendingChestCarry pending in pendingChestCarries.Values)
                if (pending.sourceId == sourceId && !pending.sourceAccepted) return;
            chestCarryScratch.Clear();
            chestCarryScratch.Add(new CachedChestData(source));
            bool doubleTeleporters = LocalHasDoubleTeleporters(player);
            if (IsClient) AnnounceChestCarry(item, chestCarryScratch, doubleTeleporters, source);
            else RegisterHostLocalCarry(item, chestCarryScratch, doubleTeleporters, source);
        }

        private bool IsChestCarrySourceTerminal(int id)
        {
            int resolvedId = ResolveChestIdAlias(id);
            EnvironmentState state;
            if (environmentState.environmentStates.TryGetValue(id, out state)
                && state.kind == EnvironmentChest && state.lastStatus == EnvironmentChestCarried) return true;
            if (resolvedId != id && environmentState.environmentStates.TryGetValue(resolvedId, out state)
                && state.kind == EnvironmentChest && state.lastStatus == EnvironmentChestCarried) return true;
            foreach (PendingChestCarry pending in pendingChestCarries.Values)
                if ((pending.sourceId == id || pending.sourceId == resolvedId) && pending.sourceAccepted) return true;
            return false;
        }

        private Chest FindChestCarrySource(int id, Vector2 position)
        {
            EnvironmentState state;
            if (environmentState.environmentStates.TryGetValue(id, out state) && state.bossRewardChestInstance != null)
                return state.bossRewardChestInstance;
            // Chest IDs use half-cells. Check the original half-pixel tolerance
            // against the wire position before ranking even the first candidate.
            const float tolerance = 1f / 32f;
            Chest closest = null;
            float bestSqr = float.MaxValue;
            bool ambiguous = false;
            if (StaticReferenceManager.AllChests != null)
            {
                for (int i = 0; i < StaticReferenceManager.AllChests.Count; i++)
                {
                    Chest candidate = StaticReferenceManager.AllChests[i];
                    if (candidate == null || EnvironmentId(EnvironmentChest, candidate) != id) continue;
                    Vector2 delta = (Vector2)candidate.transform.position - position;
                    if (!(Math.Abs(delta.x) <= tolerance && Math.Abs(delta.y) <= tolerance)) continue;
                    float sqr = delta.sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        closest = candidate;
                        bestSqr = sqr;
                        ambiguous = false;
                    }
                    else if (sqr == bestSqr && !ReferenceEquals(candidate, closest)) ambiguous = true;
                }
            }
            return ambiguous ? null : closest;
        }

        private static void RetireChestCarrySource(Chest source, ChestTeleporterItem item)
        {
            AkSoundEngine.PostEvent("Play_OBJ_chestwarp_use_01", source.gameObject);
            SpawnManager.SpawnVFX(item.TeleportVFX, source.sprite.WorldCenter, Quaternion.identity, true);
            source.GetAbsoluteParentRoom().DeregisterInteractable(source);
            source.DeregisterChestOnMinimap();
            if (source.majorBreakable != null) source.majorBreakable.TemporarilyInvulnerable = true;
            UnityEngine.Object.Destroy(source.gameObject, 0.8f);
        }

        private void PublishChestCarrySource(Chest source, ChestCarryWire.Record record, int slot, uint token,
            ChestTeleporterItem item)
        {
            EnvironmentState state;
            environmentState.environmentStates.TryGetValue(record.sourceId, out state);
            uint revision = state == null ? 1u : state.revision + 1u;
            if (revision == 0u) revision = 1u;
            state = new EnvironmentState {
                id = record.sourceId, kind = EnvironmentChest, revision = revision,
                position = new Vector2(record.x, record.y), lastStatus = EnvironmentChestCarried,
                chestCarrySlot = (byte)slot, chestCarryToken = token,
                bossRewardChest = state == null ? null : state.bossRewardChest,
                bossRewardChestSpawned = state != null && state.bossRewardChestSpawned,
                bossRewardChestInstance = state == null ? null : state.bossRewardChestInstance
            };
            environmentState.environmentStates[state.id] = state;
            RetireChestCarrySource(source, item);
            PublishEnvironmentState(state, EnvironmentChestCarried);
        }

        private void AcceptChestCarrySource(PendingChestCarry pending)
        {
            if (pending.sourceId == 0 || pending.sourceAccepted || !pending.authorityReceived) return;
            List<CachedChestData> cached = ChestCarryChestos(pending.item);
            if (cached == null) return;
            pending.sourceAccepted = true;
            cached.Add(pending.chests[0]);
            if (pending.source != null)
                RetireChestCarrySource(pending.source, pending.item);
        }

        private bool TryReplayChestCarrySource(int id, Vector2 position)
        {
            EnvironmentState state = environmentState.environmentStates[id];
            if (state.chestCarryApplied) return true;
            PendingChestCarry pending;
            if (state.chestCarrySlot == mySlot && pendingChestCarries.TryGetValue(state.chestCarryToken, out pending)
                && pending.sourceId == id)
            {
                AcceptChestCarrySource(pending);
                state.chestCarryApplied = pending.sourceAccepted;
                return state.chestCarryApplied;
            }
            Chest source = FindChestCarrySource(id, position);
            if (source == null)
            {
                state.chestCarryApplied = state.bossRewardChest != null;
                return state.chestCarryApplied;
            }
            ChestTeleporterItem item = (ChestTeleporterItem)PickupObjectDatabase.GetById(573);
            RetireChestCarrySource(source, item);
            state.chestCarryApplied = true;
            return true;
        }

        private void RepeatChestCarrySources(List<ChestCarryWire.Record> records)
        {
            foreach (ChestCarryWire.Record record in records)
            {
                if (record.sourceId == 0 || record.sourceFloor != hostFloorCounter) continue;
                EnvironmentState state;
                if (environmentState.environmentStates.TryGetValue(record.sourceId, out state)
                    && state.lastStatus == EnvironmentChestCarried)
                    PublishEnvironmentState(state, EnvironmentChestCarried);
            }
        }

        private void ClearHostChestCarries()
        {
            hostChestCarries.Clear();
            hostChestCarryOrder.Clear();
            hostCarryResolvedTokens.Clear();
            hostCarryResolvedOrder.Clear();
            hostCarryResolvePackets.Clear();
            hostCarryResolvePacketOrder.Clear();
            chestCarryFloor = -1;
            chestCarryPlanAt = 0f;
        }

        private void ClearChestCarrySources()
        {
            chestCarryLedgers.Clear();
            chestCarryResolvedKeys.Clear();
            chestCarryResolvedOrder.Clear();
            foreach (uint token in new List<uint>(pendingChestCarryOrder))
            {
                PendingChestCarry pending;
                if (!pendingChestCarries.TryGetValue(token, out pending)) continue;
                if (pending.sourceId != 0 && pending.sourceAccepted)
                {
                    for (int index = 0; index < pending.records.Count; index++)
                    {
                        ChestCarryWire.Record record = pending.records[index];
                        record.sourceId = record.sourceFloor = 0;
                        record.x = record.y = 0f;
                        pending.records[index] = record;
                    }
                    pending.packet = ChestCarryWire.BuildCarry(token, mySlot, pending.records);
                    pending.sourceId = 0;
                }
                pending.source = null;
                pending.firstSentAt = Time.unscaledTime;
                pending.nextRetryAt = Time.unscaledTime + ChestCarryReannounceDelay;
                pending.resolveGiveUpLogged = false;
            }
        }
    }
}
