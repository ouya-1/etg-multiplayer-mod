using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace EtgMultiplayer
{
    public static class VitalsRecoveryContainerTests
    {
        public static int Main() { return EtgMultiplayerPlugin.RunVitalsRecoveryContainers(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class FloorDescriptor
        {
            public uint epoch;
            public int generation, seed, nextIndex;
            public string scene;
            public byte bossRushMode, pastMode, arkReset, shortcutFloor;
            public bool firstShortcutFloor, rainbow;
            public byte[] ratSolution;
        }
        private sealed class CheckpointNativeContext { public int Sentinel; public bool rainbow; }
        private sealed class CoopLife
        {
            public Guid identity;
            public int deaths, revivedDeaths, reviveFloor;
            public bool downed;
        }
        private sealed class PlayerRunStats
        {
            public int slot, Sentinel;
            public uint equipmentRevision;
            public string cardItemsText = "", cardResources = "";
            public readonly List<int> cardItems = new List<int>();
        }
        private const string ResourcefulRatScene = "tt_resourcefulrat";
        private const int RatSolutionBytes = 6;
        private static class BossRushRoutes
        {
            public static bool ValidDestination(byte mode, int index, string scene)
            { return mode == 0 && index == 1 && scene == "tt_castle"; }
        }
        private static bool ValidPastRoute(FloorDescriptor floor) { return floor.pastMode == 0; }
        private static bool ValidShortcutRoute(FloorDescriptor floor) { return floor.shortcutFloor == 0; }
        private static bool ValidRatSolution(byte[] solution) { throw Outside(); }
        private static void ValidateNpcTradeCheckpoint(HostCheckpoint checkpoint)
        {
            RequireRecovery(checkpoint != null && checkpoint.npcTransactions != null, "Missing fixture checkpoint.");
        }
        private static void ValidateNpcCheckpoint(CheckpointPlayer player, uint epoch, int floor)
        {
            ValidateNpcContributionInventory(player.npcContributions, player.identity, player.inventory);
        }
        private static void WriteCheckpointNativeContext(BinaryWriter writer, CheckpointNativeContext native)
        {
            writer.Write(native.Sentinel); writer.Write(native.rainbow);
        }
        private static CheckpointNativeContext ReadCheckpointNativeContext(BinaryReader reader)
        {
            return new CheckpointNativeContext { Sentinel = reader.ReadInt32(), rainbow = reader.ReadBoolean() };
        }
        private void WriteRunStatsRecord(byte[] bytes, int offset, int slot, PlayerRunStats stats, bool network = false,
            string equipment = null, Func<int,int> recoveryCardId = null)
        {
            bytes[offset] = (byte)slot;
            Array.Copy(BitConverter.GetBytes(stats.Sentinel), 0, bytes, offset + 1, 4);
#if RECOVERY_PICKUP_REFS
            WriteRunStatsCard(bytes, offset + StatsCardOffset, stats, pickupWireMap, network, equipment, recoveryCardId);
#endif
            bytes[offset + StatsRecordSize - 1] = 113;
        }
        private static PlayerRunStats ReadRunStatsRecord(byte[] bytes, int offset)
        {
            if (bytes.Length - offset < StatsRecordSize || bytes[offset + StatsRecordSize - 1] != 113)
                throw new InvalidDataException("Fixture statistics boundary was consumed.");
            var row = new PlayerRunStats { slot = bytes[offset], Sentinel = BitConverter.ToInt32(bytes, offset + 1) };
#if RECOVERY_PICKUP_REFS
            row.cardItemsText = ReadCardText(bytes, offset + StatsCardOffset + StatsCardItemsSize, StatsCardItemsTextBytes);
#endif
            return row;
        }
#if RECOVERY_PICKUP_REFS
        private static readonly List<int> stockEquipment = new List<int>();
        private static readonly List<int>[] stockByKind = { null, new List<int>(), new List<int>(), new List<int>() };
        private static void InstallContainerStock()
        {
            foreach (string type in File.ReadAllLines("stock-classes.txt"))
            {
                int id = PickupObjectDatabase.Objects.Count;
                PickupObject item;
                switch (type)
                {
                    case "null": item = null; break;
                    case "Gun": item = new Gun(); break;
                    case "CathedralCrestItem": case "BasicStatPickup": item = new PassiveItem(); break;
                    case "MetronomeItem": item = new MetronomeItem(); break;
                    case "SpawnObjectPlayerItem": case "HealPlayerItem": item = new PlayerItem(); break;
                    default: item = new PickupObject(); break; // occupied, but not used as sample equipment
                }
                PickupObjectDatabase.Objects.Add(item);
                if (item == null) continue;
                item.PickupObjectId = id;
                byte kind = EquipmentKind(item);
                if (id == 0 || kind == 0) continue; // Scoreboard does not list zero.
                stockEquipment.Add(id);
                if (id != 305) stockByKind[kind].Add(id); // inject the Crest only when requested
            }
            Instance.pickupWireMap = CompatPickupWireMap.Build(PickupObjectDatabase.Objects, new CompatPickupCatalog());
            Check(!Instance.pickupWireMap.HasExternal && stockEquipment.Count >= 416, "audited stock directory and distinct equipment text IDs");
        }
#endif
        private static string EquipmentText(int count, int seed)
        {
            List<string> identifiers = new List<string>();
            for (int index = 0; index < count; index++)
            {
                int id = seed + index;
#if RECOVERY_PICKUP_REFS && !HISTORICAL_CONTAINER_INPUTS
                id = stockEquipment[id % stockEquipment.Count];
#endif
                identifiers.Add(id.ToString(CultureInfo.InvariantCulture));
            }
            return string.Join(",", identifiers.ToArray());
        }
        private static RecoveryInventory ContainerInventory(int count, bool crest)
        {
            RecoveryInventory inventory = new RecoveryInventory { health = 3f, keys = 11, currency = 37, blanks = 2 };
            for (int index = 0; index < count; index++)
            {
                byte kind = count == 416 ? (index < 128 ? (byte)1 : index < 384 ? (byte)2 : (byte)3) : (byte)2;
                List<RecoveryEquipment> items = kind == 1 ? inventory.guns : kind == 2 ? inventory.passives : inventory.actives;
                int identifier = 1000 + index;
#if RECOVERY_PICKUP_REFS && !HISTORICAL_CONTAINER_INPUTS
                identifier = stockByKind[kind][items.Count % stockByKind[kind].Count];
#endif
                if (crest && kind == 2 && items.Count == 0) identifier = 305;
                items.Add(new RecoveryEquipment { state = new PickupState { pickupId = identifier, kind = kind } });
            }
            StatModifier permanent = StatModifier.Create(PlayerStats.StatType.Damage, StatModifier.ModifyMethod.MULTIPLICATIVE, 2f);
            StatModifier temporary = StatModifier.Create(PlayerStats.StatType.Damage, StatModifier.ModifyMethod.MULTIPLICATIVE, 2f);
            temporary.isMeatBunBuff = true;
            inventory.modifiers.Add(permanent); inventory.modifiers.Add(temporary);
            return inventory;
        }
        private static CrestRecoverySnapshot ContainerCrest(RecoveryInventory inventory, Guid owner, byte slot)
        {
            Guid token = Guid.NewGuid();
            CrestRecoverySnapshot crest = new CrestRecoverySnapshot();
            if (inventory.passives.Count > 0) crest.items.Add(token, 0);
            CrestOfferingFrame frame = new CrestOfferingFrame {
                command = CrestOfferingCommand.Commit, operation = Guid.NewGuid(), requester = owner, token = token,
                epoch = 7, request = 3, floor = 1, door = 31, slot = slot
            };
            frame.offerings.Add(owner, token);
            crest.transactions.Add(frame);
            return crest;
        }
        private static CheckpointPlayer ContainerPlayer(int count, bool crest, byte slot)
        {
            Guid identity = Guid.NewGuid();
            RecoveryInventory inventory = ContainerInventory(count, crest);
            CheckpointPlayer player = new CheckpointPlayer {
                identity = identity, slot = slot, nativeSaveSlot = SaveManager.SaveSlot.C, inventory = inventory,
                crest = crest ? ContainerCrest(inventory, identity, slot) : null,
                vitals = new PlayerVitals { Sentinel = 700 + slot, equipText = EquipmentText(count, 8000 + slot * 1000) },
                sessionStats = new GameStats { Sentinel = 810 + slot }, savedStats = new GameStats { Sentinel = 910 + slot },
                npcTransactions = new byte[] { 41, slot, 43, 44 }
            };
            player.synergies.Add(121 + slot); player.synergies.Add(181 + slot);
            return player;
        }
        private static void CheckCrest(CrestRecoverySnapshot expected, CrestRecoverySnapshot actual, string label)
        {
            Check((expected == null) == (actual == null), label + " presence");
            if (expected == null || actual == null) return;
            Check(actual.items.Count == expected.items.Count && actual.transactions.Count == 1, label + " counts");
            foreach (var item in expected.items)
                Check(actual.items.ContainsKey(item.Key) && actual.items[item.Key] == item.Value, label + " inventory-token");
            Check(actual.transactions[0].operation == expected.transactions[0].operation
                && actual.transactions[0].token == expected.transactions[0].token
                && actual.transactions[0].offerings.ContainsKey(expected.transactions[0].requester), label + " transaction");
        }
        private static void CheckContainerInventory(RecoveryInventory saved, RecoveryInventory loaded, bool legacy, string label)
        {
            Check(loaded != null, label + " inventory-present");
            if (loaded == null) return;
            Check(loaded.guns.Count == saved.guns.Count && loaded.passives.Count == saved.passives.Count
                && loaded.actives.Count == saved.actives.Count && loaded.currency == 37 && loaded.keys == 11,
                label + " inventory-shape-and-resources");
            Check(CardItemsText(RecoveryInventoryItems(loaded)) == CardItemsText(RecoveryInventoryItems(saved)),
                label + " all-inventory-identifiers");
            Check(loaded.modifiers.Count == 2 && loaded.modifiers[0].amount == 2f && loaded.modifiers[1].amount == 2f,
                label + " modifier-values");
#if EXPECT_MEATBUN
            Check(!loaded.modifiers[0].isMeatBunBuff && loaded.modifiers[1].isMeatBunBuff == !legacy,
                label + " integrated-meatbun-and-permanent-flags");
#endif
        }
        private static void CheckContainerPlayer(CheckpointPlayer saved, CheckpointPlayer loaded, bool legacy, string label)
        {
            Check(loaded != null, label + " player-decoded");
            if (loaded == null) return;
            string expected = legacy ? CardItemsText(RecoveryInventoryItems(saved.inventory)) : saved.vitals.equipText;
            Check(loaded.identity == saved.identity && loaded.slot == saved.slot
                && loaded.nativeSaveSlot == saved.nativeSaveSlot, label + " identity");
            Check(loaded.vitals.equipText == expected, label + " entire-equipment-text");
            Check(loaded.vitals.Sentinel == saved.vitals.Sentinel && loaded.sessionStats.Sentinel == saved.sessionStats.Sentinel
                && loaded.savedStats.Sentinel == saved.savedStats.Sentinel && loaded.synergies.SetEquals(saved.synergies),
                label + " vitals-native-stats-and-synergies-aligned");
            Check(loaded.npcTransactions.Length == 4 && loaded.npcTransactions[1] == saved.slot
                && loaded.npcTransactions[3] == 44, label + " npc-ledger-aligned");
            CheckCrest(saved.crest, loaded.crest, label + " crest");
            CheckContainerInventory(saved.inventory, loaded.inventory, legacy, label);
        }
#if RECOVERY_PICKUP_REFS && !HISTORICAL_CONTAINER_INPUTS
        // The same valid body worked immediately before this probe. Without an installed map,
        // default arguments must not accidentally turn a whole-container write/read into raw local IDs.
        private static void CheckMissingDirectory(string label, Func<byte[]> encode, Func<bool> accepted)
        {
            var installed = Instance.pickupWireMap;
            Instance.pickupWireMap = null;
            try
            {
                bool rejected = false;
                try { encode(); } catch (InvalidDataException) { rejected = true; }
                Check(rejected, label + " no-directory write rejected");
                Check(!accepted(), label + " no-directory read rejected");
            }
            finally { Instance.pickupWireMap = installed; }
        }
        private static void CheckFixedEquipmentPrefixes()
        {
            string vitals = EquipmentText(416, 8000), card = EquipmentText(416, 12000);
            byte[] v = new byte[VitalsRecordSize], s = new byte[StatsRecordSize];
            WriteVitalsRecord(v, 0, 0, new PlayerVitals { equipText = vitals });
            Instance.WriteRunStatsRecord(s, 0, 0, new PlayerRunStats { cardItemsText = card });
            string vp = ReadVitalsRecord(v, 0).equipText, sp = ReadRunStatsRecord(s, 0).cardItemsText;
            Check(vitals != card && new HashSet<string>(vitals.Split(',')).Count == 416
                && new HashSet<string>(card.Split(',')).Count == 416, "distinct full equipment text: 416 IDs on both rows");
            Check(vp.Length > 0 && vp.Length < VitalsEquipBytes && vitals.StartsWith(vp + ",", StringComparison.Ordinal)
                && sp.Length > 0 && sp.Length < StatsCardItemsTextBytes && card.StartsWith(sp + ",", StringComparison.Ordinal),
                "fixed Vitals/card records carry only complete-ID prefixes, not the full 416-ID tails");
        }
#endif
        private static void ClientContainerCase(int count, bool crest, bool legacy)
        {
            string label = "client count=" + count + " crest=" + crest + " legacy=" + legacy;
            CheckpointPlayer owner = ContainerPlayer(count, crest, 1);
            ClientRecoveryJournal saved = new ClientRecoveryJournal {
                identity = owner.identity, host = Guid.NewGuid(), slot = 1, nativeSaveSlot = SaveManager.SaveSlot.B,
                epoch = 7, floor = 3, nextDrop = 1000, address = "127.0.0.1:7777", position = new UnityEngine.Vector2(2f, 3f),
                inventory = owner.inventory, crest = owner.crest, vitals = owner.vitals,
                incomeBranch = Guid.NewGuid(), incomeCommit = 109, incomeCumulative = 117,
                gunSoulWorldSequence = 179, npcTransactions = new byte[] { 51, 52, 53, 54 }
            };
            saved.grants.Add(83); saved.grants.Add(89);
            saved.drops.Add(new RecoveryDrop { operation = 201, rejected = true, packet = new byte[] { 7, 8, 9 } });
            byte[] payload = legacy ? EncodeLegacyClientJournal(saved) : EncodeClientJournal(saved);
            ClientRecoveryJournal loaded = DecodeClientJournal(payload);
#if RECOVERY_PICKUP_REFS && !HISTORICAL_CONTAINER_INPUTS
            if (!legacy && !crest && count == 0)
                CheckMissingDirectory("client", () => EncodeClientJournal(saved), () => DecodeClientJournal(payload) != null);
#endif
            Check(loaded != null, label + " decoded");
            if (loaded == null) return;
            string expected = legacy ? CardItemsText(RecoveryInventoryItems(saved.inventory)) : saved.vitals.equipText;
            Check(loaded.vitals.equipText == expected, label + " entire-equipment-text");
            Check(loaded.identity == saved.identity && loaded.host == saved.host && loaded.nativeSaveSlot == saved.nativeSaveSlot
                && loaded.vitals.Sentinel == saved.vitals.Sentinel && loaded.incomeCommit == 109 && loaded.incomeCumulative == 117,
                label + " identity-vitals-and-income-aligned");
            Check(loaded.grants.SetEquals(saved.grants) && loaded.drops.Count == 1 && loaded.drops[0].operation == 201
                && loaded.drops[0].rejected && loaded.drops[0].packet.Length == 3 && loaded.drops[0].packet[2] == 9,
                label + " grants-and-drops-aligned");
            Check(loaded.npcTransactions.Length == 4 && loaded.npcTransactions[3] == 54
                && loaded.gunSoulWorldSequence == 179, label + " npc-and-world-sequence-aligned");
            CheckCrest(saved.crest, loaded.crest, label + " crest");
            CheckContainerInventory(saved.inventory, loaded.inventory, legacy, label);
            if (!legacy)
            {
                byte[] extra = new byte[payload.Length + 1];
                Array.Copy(payload, extra, payload.Length);
                Check(DecodeClientJournal(extra) == null, label + " suffix-not-swallowed");
                Array.Resize(ref payload, payload.Length - 1);
                Check(count == 0 ? DecodeClientJournal(payload) != null : DecodeClientJournal(payload) == null,
                    label + (count == 0 ? " absent-empty-tail-remains-readable" : " truncated-equipment-tail-rejected"));
            }
        }
        private static void PlayerContainerCase(int count, bool crest, bool legacy)
        {
            string label = "player count=" + count + " crest=" + crest + " legacy=" + legacy;
            CheckpointPlayer saved = ContainerPlayer(count, crest, 1);
            byte[] payload = legacy ? EncodeLegacyCheckpointPlayer(saved) : EncodeCheckpointPlayer(saved);
            CheckContainerPlayer(saved, DecodeCheckpointPlayer(payload), legacy, label);
#if RECOVERY_PICKUP_REFS && !HISTORICAL_CONTAINER_INPUTS
            if (!legacy && !crest && count == 0)
                CheckMissingDirectory("player", () => EncodeCheckpointPlayer(saved), () => DecodeCheckpointPlayer(payload) != null);
#endif
            if (!legacy)
            {
                byte[] extra = new byte[payload.Length + 1];
                Array.Copy(payload, extra, payload.Length);
                Check(DecodeCheckpointPlayer(extra) == null, label + " suffix-not-swallowed");
                Array.Resize(ref payload, payload.Length - 1);
                Check(count == 0 ? DecodeCheckpointPlayer(payload) != null : DecodeCheckpointPlayer(payload) == null,
                    label + (count == 0 ? " absent-empty-tail-remains-readable" : " truncated-equipment-tail-rejected"));
            }
        }
        private static void HostContainerCase(int count, bool crest, bool legacy)
        {
            string label = "host count=" + count + " crest=" + crest + " legacy=" + legacy;
            HostCheckpoint saved = new HostCheckpoint {
                id = Guid.NewGuid(), created = DateTime.UtcNow.Ticks, epoch = 7, layout = 17, hostSeed = 19,
                incomeBranch = Guid.NewGuid(), incomeCommit = 239, incomeCumulative = 241,
                floor = new FloorDescriptor { epoch = 7, generation = 3, seed = 23, nextIndex = 1, scene = "tt_castle" },
                native = new CheckpointNativeContext { Sentinel = 251, rainbow = true },
                npcTransactions = new byte[] { 61, 62, 63, 64 }
            };
            for (byte slot = 0; slot < 2; slot++)
            {
                CheckpointPlayer player = ContainerPlayer(count, crest, slot);
                saved.players.Add(slot, player);
                saved.stats.Add(slot, new PlayerRunStats { slot = slot, Sentinel = 301 + slot,
                    cardItemsText = EquipmentText(count, 12000 + slot * 1000) });
                saved.lives.Add(slot, new CoopLife { identity = player.identity, deaths = 5 + slot,
                    revivedDeaths = 2, reviveFloor = 1, downed = slot == 1 });
            }
            saved.host = saved.players[0].identity;
            byte[] payload = legacy ? EncodeLegacyHostCheckpoint(saved) : EncodeHostCheckpoint(saved);
            HostCheckpoint loaded = DecodeHostCheckpoint(payload);
#if RECOVERY_PICKUP_REFS && !HISTORICAL_CONTAINER_INPUTS
            if (!legacy && !crest && count == 0)
                CheckMissingDirectory("host", () => EncodeHostCheckpoint(saved), () => DecodeHostCheckpoint(payload) != null);
#endif
            Check(loaded != null, label + " decoded");
            if (loaded == null) return;
            Check(loaded.id == saved.id && loaded.host == saved.host && loaded.epoch == 7 && loaded.layout == 17
                && loaded.hostSeed == 19 && loaded.floor.scene == "tt_castle" && loaded.floor.rainbow
                && loaded.native.Sentinel == 251 && loaded.incomeCommit == 239 && loaded.incomeCumulative == 241,
                label + " header-native-and-income-aligned");
            Check(loaded.players.Count == 2 && loaded.stats.Count == 2 && loaded.lives.Count == 2,
                label + " complete-roster");
            for (int slot = 0; slot < 2; slot++)
            {
                CheckContainerPlayer(saved.players[slot], loaded.players[slot], legacy, label + " slot=" + slot);
                string expected = legacy ? CardItemsText(RecoveryInventoryItems(saved.players[slot].inventory))
                    : saved.stats[slot].cardItemsText;
                Check(loaded.stats[slot].Sentinel == 301 + slot && loaded.stats[slot].cardItemsText == expected,
                    label + " following-stats-and-equipment-slot=" + slot);
                Check(loaded.lives[slot].identity == saved.players[slot].identity && loaded.lives[slot].deaths == 5 + slot
                    && loaded.lives[slot].revivedDeaths == 2 && loaded.lives[slot].reviveFloor == 1
                    && loaded.lives[slot].downed == (slot == 1), label + " following-life-slot=" + slot);
            }
            Check(loaded.npcTransactions.Length == 4 && loaded.npcTransactions[3] == 64, label + " trailing-npc-ledger");
            if (!legacy)
            {
                Array.Resize(ref payload, payload.Length - 1);
                Check(DecodeHostCheckpoint(payload) == null, label + " truncated-outer-equipment-tail-rejected");
            }
        }
        public static int RunVitalsRecoveryContainers()
        {
            checks = failures = 0;
            Setup(new PlayerController(), true);
#if RECOVERY_PICKUP_REFS
            InstallContainerStock();
#endif
#if RECOVERY_PICKUP_REFS && !HISTORICAL_CONTAINER_INPUTS
            CheckFixedEquipmentPrefixes();
#endif
            foreach (int count in new[] { 0, 80, 416 })
                foreach (bool crest in new[] { false, true })
                    foreach (bool legacy in new[] { false, true })
                    {
                        int selectedCount = count;
                        bool selectedCrest = crest, selectedLegacy = legacy;
                        Case("client-container", delegate { ClientContainerCase(selectedCount, selectedCrest, selectedLegacy); });
                        Case("player-container", delegate { PlayerContainerCase(selectedCount, selectedCrest, selectedLegacy); });
                        Case("host-container", delegate { HostContainerCase(selectedCount, selectedCrest, selectedLegacy); });
                    }
            Console.WriteLine("VITALS-RECOVERY-CONTAINERS checks=" + checks + " failures=" + failures + " nativeUnity=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
