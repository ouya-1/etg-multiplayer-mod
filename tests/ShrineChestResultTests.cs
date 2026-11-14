using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void RunShrineChestResultCases()
        {
            Case("chest-result-codec-and-direction", delegate {
                ShrineChestResult result = new ShrineChestResult { prefab = 5, lootKind = 2, chestType = 2,
                    flags = ShrineChestResult.Locked | ShrineChestResult.Mimic, x = 10.25f, y = -3.5f, z = 0.125f,
                    stateFlags = ShrineRules.StateFlagRelayPending | 1 };
                byte[] packet = ShrineRules.BuildChestResult(ProtocolRevision, 2, 5, 17, 10, -4,
                    ShrineOutcome.RngChest, 21, result);
                ShrineUseFields fields;
                Check(ShrineRules.ReadUse(packet, ProtocolRevision, out fields), "valid full result rejected");
                Check(packet.Length == 51 && fields.senderSlot == 2 && fields.requesterBinding == 21
                    && fields.chest.prefab == 5 && fields.chest.lootKind == 2 && fields.chest.chestType == 2
                    && fields.chest.flags == result.flags && fields.chest.x == 10.25f
                    && fields.chest.y == -3.5f && fields.chest.z == 0.125f, "result fields lost");
                byte[] truncated = new byte[32]; Array.Copy(packet, truncated, truncated.Length);
                Check(!ShrineRules.IsUseShape(truncated, ProtocolRevision), "legacy reroll relay accepted");
                foreach (int offset in new int[] { 32, 33, 34, 35, 37, 50 })
                {
                    byte[] malformed = (byte[])packet.Clone(); malformed[offset] = 255;
                    Check(!ShrineRules.IsUseShape(malformed, ProtocolRevision), "invalid field accepted at " + offset);
                }
                foreach (int offset in new int[] { 38, 42, 46 })
                {
                    byte[] malformed = (byte[])packet.Clone();
                    Array.Copy(BitConverter.GetBytes(float.NaN), 0, malformed, offset, 4);
                    Check(!ShrineRules.IsUseShape(malformed, ProtocolRevision), "nonfinite position accepted");
                }
                Array.Copy(BitConverter.GetBytes(ShrineRules.UseOutcomeRequested), 0, packet, 24, 4);
                Check(!ShrineRules.IsUseShape(packet, ProtocolRevision), "client request can carry authoritative result");
            });
            foreach (ShrineOutcome source in new ShrineOutcome[] { ShrineOutcome.RngChest, ShrineOutcome.RewardChest,
                ShrineOutcome.RoomClearChest })
                foreach (byte prefab in new byte[] { 1, 2, 3, 4, 5, 6, 7 })
                {
                    ShrineOutcome capturedSource = source;
                    byte capturedPrefab = prefab;
                    Case("chest-result-native-entry-" + source + "-prefab-" + prefab, delegate {
                        EtgMultiplayerPlugin host = Fresh(false);
                        RewardManager rewards = GameManager.Instance.RewardManager;
                        rewards.nextPrefab = capturedPrefab;
                        rewards.nextGun = capturedPrefab % 2 == 0;
                        ShrineReplayEntry entry = new ShrineReplayEntry { outcome = capturedSource,
                            cell = new IntVector2(12, 13), stateFlags = (byte)((byte)capturedSource | ShrineRules.StateFlagRelayPending) };
                        Chest authored = host.AuthorShrineChestResult(entry);
                        Check(authored != null && entry.chestResult.prefab == capturedPrefab,
                            "host did not capture the actual native prefab");
                        Check(rewards.rngCalls == (capturedSource == ShrineOutcome.RngChest ? 1 : 0)
                            && rewards.rewardCalls == (capturedSource == ShrineOutcome.RewardChest ? 1 : 0)
                            && rewards.roomClearCalls == (capturedSource == ShrineOutcome.RoomClearChest ? 1 : 0),
                            "wrong native reward entry");
                        ShrineChestResult result = entry.chestResult;
                        EtgMultiplayerPlugin client = Fresh(true);
                        UnityEngine.Random.nextValue = 0f;
                        rewards = GameManager.Instance.RewardManager;
                        rewards.nextPrefab = 1; rewards.nextGun = !rewards.nextGun;
                        Chest replica = client.SpawnShrineChestResult(result, RoomLookup.room);
                        Check(replica.prefabKind == capturedPrefab && replica.IsRainbowChest == authored.IsRainbowChest
                            && replica.IsLocked == authored.IsLocked && replica.initializations == 1,
                            "client changed host prefab/state or skipped native initialization");
                        Check(replica.lootTable.lootTable == (result.lootKind == 1 ? rewards.GunsLootTable : rewards.ItemsLootTable),
                            "client chose a different reward table");
                        if (replica.IsRainbowChest)
                            Check(replica.lootTable.overrideItemLootTables[0] == replica.lootTable.lootTable,
                                "rainbow first loot table diverged");
                        Check(rewards.rngCalls + rewards.rewardCalls + rewards.roomClearCalls == 0
                            && UnityEngine.Random.reads == 0, "client re-entered reward selection or randomized chest initialization");
                    });
                }
            foreach (ushort special in new ushort[] { 0, ShrineChestResult.Rainbow, ShrineChestResult.Glitch,
                ShrineChestResult.Mimic })
            {
                ushort captured = special;
                Case("chest-result-special-" + special, delegate {
                    EtgMultiplayerPlugin client = Fresh(true);
                    ShrineChestResult result = new ShrineChestResult { prefab = 1, lootKind = 1, chestType = 2,
                        identifier = captured == ShrineChestResult.Rainbow ? (byte)2 : (byte)0,
                        flags = (ushort)(captured | ShrineChestResult.Locked | ShrineChestResult.LockBroken
                            | ShrineChestResult.Sealed | ShrineChestResult.PreventFuse),
                        x = 20.25f, y = 30.5f, z = 0.125f };
                    UnityEngine.Random.nextValue = 0.15f;
                    Chest replica = client.SpawnShrineChestResult(result, RoomLookup.room);
                    Check(replica.IsRainbowChest == (captured == ShrineChestResult.Rainbow)
                        && replica.IsGlitched == (captured == ShrineChestResult.Glitch)
                        && replica.IsMimic == (captured == ShrineChestResult.Mimic), "special state re-rolled");
                    Check(replica.IsLocked && replica.IsLockBroken && replica.IsSealed && replica.PreventFuse
                        && (byte)replica.ChestIdentifier == result.identifier && (byte)replica.ChestType == 2,
                        "native lock/identifier/type flags lost");
                    Check(replica.transform.position.x == 20.25f && replica.transform.position.y == 30.5f
                        && replica.transform.position.z == 0.125f && UnityEngine.Random.reads == 0,
                        "actual position changed or RNG consumed");
                });
            }
            foreach (float roll in new float[] { 0.05f, 0.15f, 0.25f })
            {
                float capturedRoll = roll;
                Case("chest-result-captures-initialized-special-" + roll, delegate {
                    EtgMultiplayerPlugin host = Fresh(false);
                    UnityEngine.Random.nextValue = capturedRoll;
                    ShrineReplayEntry entry = new ShrineReplayEntry { outcome = ShrineOutcome.RngChest,
                        cell = new IntVector2(12, 13), stateFlags = 9 };
                    Chest original = host.AuthorShrineChestResult(entry);
                    ShrineChestResult result = entry.chestResult;
                    Check(((result.flags & ShrineChestResult.Rainbow) != 0) == original.IsRainbowChest
                        && ((result.flags & ShrineChestResult.Glitch) != 0) == original.IsGlitched
                        && ((result.flags & ShrineChestResult.Mimic) != 0) == original.IsMimic,
                        "host captured prefab defaults instead of actual initialized flags");
                    EtgMultiplayerPlugin client = Fresh(true);
                    Chest replica = client.SpawnShrineChestResult(result, RoomLookup.room);
                    Check(original.IsRainbowChest == replica.IsRainbowChest && original.IsGlitched == replica.IsGlitched
                        && original.IsMimic == replica.IsMimic && original.IsLocked == replica.IsLocked,
                        "client failed to apply captured special outcome");
                });
            }
            Case("chest-result-before-state-departed-owner-and-repeat", delegate {
                EtgMultiplayerPlugin client = Fresh(true);
                ShrineController shrine = new ShrineController();
                ShrineChestResult result = new ShrineChestResult { prefab = 5, lootKind = 2,
                    flags = ShrineChestResult.Locked, x = 12, y = 13, stateFlags = 9 };
                byte[] packet = ShrineRules.BuildChestResult(ProtocolRevision, 3, ShrineIdOf(shrine), 17,
                    12, 13, ShrineOutcome.RngChest, 77, result);
                client.HandleShrineUseRelayPacket(packet);
                Check(NativeFixture.spawns == 0, "receive pump ran native spawn");
                client.TickShrines(0);
                Check(NativeFixture.spawns == 1 && client.shrineRelaysApplied == 1,
                    "committed chest waited for departed requester or missing state ACK");
                Check(NativeFixture.createdChests[0].prefabKind == 5
                    && GameManager.Instance.RewardManager.rngCalls == 0,
                    "client result replay rerolled the host prefab");
                for (int repeat = 0; repeat < 4; repeat++)
                {
                    client.HandleShrineUseRelayPacket(packet); client.TickShrines(0);
                }
                Check(NativeFixture.spawns == 1, "repeated result spawned duplicates");
                client.ClientRecoveryBlocked = true; client.TickShrines(0);
                client.ClientRecoveryBlocked = false; client.TickShrines(0);
                client.HandleShrineUseRelayPacket(packet); client.TickShrines(0);
                Check(NativeFixture.spawns == 1, "admission recovery lost the materialized chest receipt");
            });
            Case("chest-result-late-audience-uses-original-host-object", delegate {
                EtgMultiplayerPlugin host = Fresh(false);
                AdvancedShrineController shrine = new AdvancedShrineController { IsRNGShrine = true, CanBeReused = true };
                NativeFixture.spawnChest = true;
                Accept(shrine);
                for (int tick = 0; tick < 5; tick++) host.TickShrines(0);
                Check(NativeFixture.spawns == 1, "host authored duplicate chest");
                ShrineDelivery delivery = null;
                foreach (ShrineDelivery candidate in host.shrineDeliveries.Values)
                    if (candidate.outcome != null) delivery = candidate;
                Check(delivery != null && delivery.outcome.Length == ShrineRules.ChestResultSize,
                    "host did not replace proposed outcome with actual result");
                Peer late = new Peer { assignedSlot = 2, handle = new PeerHandle { value = 2 }, originBinding = 22 };
                host.peers.Add(late.handle, late); host.remotePlayers.Add(2, late);
                host.RefreshShrineChestDeliveries();
                ShrineReplayEntry entry = host.replayedShrineOutcomes[delivery.key];
                Check(entry.chestTargets.Exists(delegate(ShrineDeliveryTarget target) { return target.slot == 2; })
                    && !delivery.targets.Exists(delegate(ShrineDeliveryTarget target) { return target.slot == 2; }),
                    "late participant missing from committed chest audience");
                byte[] packet = delivery.outcome;
                host.RefreshShrineChestDeliveries();
                Check(ReferenceEquals(packet, delivery.outcome) && NativeFixture.spawns == 1
                    && delivery.targets.Count == 1 && entry.chestTargets.Count == 1,
                    "audience refresh rerolled, duplicated targets or replaced immutable result");
            });
        }
    }
}
