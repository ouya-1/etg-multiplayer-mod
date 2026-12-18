using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal static CompatPickupWireMap CurrentRecoveryPickupMap()
        {
            return Instance == null ? null : Instance.pickupWireMap;
        }

        internal static void RequirePickupReference(bool valid, string message)
        {
            RequireRecovery(valid, message);
        }

        internal static byte RecoveryPickupKind(PickupObject item)
        {
            return EquipmentKind(item);
        }

        private readonly RunFloorDifficultySelectionCore runFloorDifficulty = new RunFloorDifficultySelectionCore();
        private RunDifficultyRules lockedRunDifficultyRules { get { return runFloorDifficulty.LockedRun; } }
        private RunDifficultyRules activeFloorDifficultyRules { get { return runFloorDifficulty.ActiveFloor; } }
        private bool hasLockedFloorDifficulty { get { return runFloorDifficulty.HasLockedFloor; } }
        private bool hasPendingFloorDifficulty { get { return runFloorDifficulty.HasPendingFloor; } }
        private uint pendingFloorDiffEpoch { get { return runFloorDifficulty.PendingEpoch; } }
        private uint pendingFloorDiffGen { get { return runFloorDifficulty.PendingGeneration; } }

        internal RunDifficultyRules GetLockedRunDifficultyRules() { return lockedRunDifficultyRules; }
        internal RunDifficultyRules GetActiveFloorDifficultyRules() { return activeFloorDifficultyRules; }
        internal int GetActiveFloorPlayerCount() { return System.Math.Max(1, (int)activeFloorDifficultyRules.ActiveFloorPlayerCount); }

        private int CountAuthoritativeFloorParticipants()
        {
            // The reservation mask includes the host and deduplicates assigned participant slots.
            return FoyerLobbyRules.Count(LobbySeatReservationMask());
        }

        private void LockRunDifficultyOnSessionStart(int startingMemberCount)
        {
            LockRunDifficultyOnSessionStart(startingMemberCount,
                gunslingerRelayStarting ? gunslingerRelayRules : lobbyDifficulty);
        }

        private void LockRunDifficultyOnSessionStart(int startingMemberCount, RunDifficultyRules rules)
        {
            runFloorDifficulty.LockOnRunStart(startingMemberCount, rules);
        }

        private RunDifficultyRules LockOrGetFloorDifficulty(uint epoch, uint generation)
        {
            RunDifficultyRules rules;
            if (RunFloorDifficultySelection.TrySelectWithoutRoster(runFloorDifficulty, epoch, generation, out rules)) return rules;
            return runFloorDifficulty.FreezeCandidate(epoch, generation, CountAuthoritativeFloorParticipants());
        }

        private void ClearPendingFloorDifficulty() { runFloorDifficulty.ClearPendingFloor(); }

        private void ApplyAuthoritativeFloorDifficulty(RunDifficultyRules rules)
        {
            runFloorDifficulty.ApplyAuthoritativeFloor(rules, !hasLockedFloorDifficulty);
            runFloorDifficulty.LockFloorKey(currentFloorDescriptor.epoch, (uint)currentFloorDescriptor.generation);
        }

        internal void ApplyContinuationRunDifficulty(RunDifficultyRules rules, bool migratedFromLegacy)
        {
            runFloorDifficulty.RestoreContinuation(rules, migratedFromLegacy);
            lobbyReadiness.ResumeRun(rules);
        }

        internal void ResetRunDifficultyState() { runFloorDifficulty.Reset(); }

        private const int MaxCheckpointPlayerBytes = 256 * 1024;
        private static readonly FieldInfo NativeSessionStats = typeof(GameStatsManager).GetField(
            "m_sessionStats", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo NativeSavedStats = typeof(GameStatsManager).GetField(
            "m_savedSessionStats", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo NativeSessionSynergies = typeof(GameStatsManager).GetField(
            "m_sessionSynergies", BindingFlags.Instance | BindingFlags.NonPublic);

        private sealed class CheckpointPlayer
        {
            public Guid identity;
            public byte slot;
            public SaveManager.SaveSlot nativeSaveSlot;
            public RecoveryInventory inventory;
            public CrestRecoverySnapshot crest;
            public GunSoulRecovery gunSoul;
            public PlayerVitals vitals;
            public GameStats sessionStats, savedStats;
            public readonly HashSet<int> synergies = new HashSet<int>();
            public readonly List<NpcContribution> npcContributions = new List<NpcContribution>();
            public byte[] npcTransactions = new byte[0];
            public NpcShopPersonal shop;
        }

        private sealed class CheckpointNativeContext
        {
            public int mode, shortcut;
            public bool turbo, rainbow;
            public string injectedFlow = "";
            public RunData run;
            public MidGameStaticShopData shop;
            public GameStats generationStats;
            public readonly HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();
            // P5-9：神龛的跨层/跨局持久块（`ShrineMeta`，字段集与生命周期见该文件头）。
            // 它随 checkpoint 的不透明 blob 走 —— `IsCompleteCheckpointPacket` 只判表头与分块，
            // 所以这里加字段需要涨独立的 `HostCheckpointFormat`，不改 income 的 `RecoveryFormat`。
            // 原始 CheckpointPlayer 布局变化仍需同步公共兼容号。
            public ShrineMeta shrine;
        }

        private sealed class HostCheckpoint
        {
            public Guid id, host;
            public long created;
            public uint epoch, layout;
            public int hostSeed;
            public bool ended;
            public FloorDescriptor floor;
            public CheckpointNativeContext native;
            // R3: the income ledger snapshot at checkpoint time.  A continuation
            // restores it on a *new* branch, so rolled-back income can never be
            // re-applied on top of the restored world.
            public Guid incomeBranch;
            public ulong incomeCommit;
            public long incomeCumulative;
            public SharedKeyCheckpoint sharedKeys;
            public byte[] npcTransactions = new byte[0];
            public byte lobbyRules = 3;
            public RunDifficultyRules DifficultyRules = RunDifficultyRules.CreateNormal();
            public bool DifficultyMigratedFromLegacy;
            // Runtime-only wire images of this frozen restore; cursors and retry timing belong to each peer.
            public byte[] restoreRaw, restorePreferred, restoreDigest;
            public readonly Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
            public readonly Dictionary<int, PlayerRunStats> stats = new Dictionary<int, PlayerRunStats>();
            public readonly Dictionary<int, CoopLife> lives = new Dictionary<int, CoopLife>();
        }

        private static GameStats CopyNativeStats(GameStats stats)
        {
            GameStats copy = new GameStats();
            if (stats != null) copy.AddStats(stats);
            return copy;
        }

        private static void WriteCheckpointStats(BinaryWriter writer, GameStats stats)
        {
            RequireRecovery(stats != null, "Missing native session statistics.");
            List<TrackedStats> values = new List<TrackedStats>();
            foreach (TrackedStats key in Enum.GetValues(typeof(TrackedStats)))
                if (stats.GetStatValue(key) != 0f) values.Add(key);
            writer.Write((ushort)values.Count);
            foreach (TrackedStats key in values)
            {
                float value = stats.GetStatValue(key);
                RequireRecovery(IsFinite(value) && Mathf.Abs(value) <= 1e12f, "Invalid native statistic.");
                writer.Write((int)key); writer.Write(value);
            }
            List<TrackedMaximums> maxima = new List<TrackedMaximums>();
            foreach (TrackedMaximums key in Enum.GetValues(typeof(TrackedMaximums)))
                if (stats.GetMaximumValue(key) != 0f) maxima.Add(key);
            writer.Write((ushort)maxima.Count);
            foreach (TrackedMaximums key in maxima)
            {
                float value = stats.GetMaximumValue(key);
                RequireRecovery(IsFinite(value) && Mathf.Abs(value) <= 1e12f, "Invalid native maximum.");
                writer.Write((int)key); writer.Write(value);
            }
            List<CharacterSpecificGungeonFlags> flags = new List<CharacterSpecificGungeonFlags>(stats.m_flags);
            flags.Sort();
            RequireRecovery(flags.Count <= 1024, "Too many character flags.");
            writer.Write((ushort)flags.Count);
            foreach (CharacterSpecificGungeonFlags flag in flags)
            {
                RequireRecovery(flag != CharacterSpecificGungeonFlags.NONE
                    && Enum.IsDefined(typeof(CharacterSpecificGungeonFlags), flag), "Invalid character flag.");
                writer.Write((int)flag);
            }
        }

        private static GameStats ReadCheckpointStats(BinaryReader reader)
        {
            GameStats stats = new GameStats();
            HashSet<int> seen = new HashSet<int>();
            int count = reader.ReadUInt16();
            RequireRecovery(count <= Enum.GetValues(typeof(TrackedStats)).Length, "Too many native statistics.");
            for (int i = 0; i < count; i++)
            {
                int key = reader.ReadInt32();
                float value = reader.ReadSingle();
                RequireRecovery(Enum.IsDefined(typeof(TrackedStats), key) && seen.Add(key)
                    && IsFinite(value) && Mathf.Abs(value) <= 1e12f, "Invalid native statistic.");
                stats.SetStat((TrackedStats)key, value);
            }
            seen.Clear();
            count = reader.ReadUInt16();
            RequireRecovery(count <= Enum.GetValues(typeof(TrackedMaximums)).Length, "Too many native maxima.");
            for (int i = 0; i < count; i++)
            {
                int key = reader.ReadInt32();
                float value = reader.ReadSingle();
                RequireRecovery(Enum.IsDefined(typeof(TrackedMaximums), key) && seen.Add(key)
                    && IsFinite(value) && Mathf.Abs(value) <= 1e12f, "Invalid native maximum.");
                stats.SetMax((TrackedMaximums)key, value);
            }
            count = reader.ReadUInt16();
            RequireRecovery(count <= 1024, "Too many native flags.");
            for (int i = 0; i < count; i++)
            {
                CharacterSpecificGungeonFlags flag = (CharacterSpecificGungeonFlags)reader.ReadInt32();
                RequireRecovery(flag != CharacterSpecificGungeonFlags.NONE
                    && Enum.IsDefined(typeof(CharacterSpecificGungeonFlags), flag) && stats.m_flags.Add(flag),
                    "Invalid or duplicate native flag.");
            }
            return stats;
        }

        private static void WriteCheckpointString(BinaryWriter writer, string value, int maximum)
        {
            RequireRecovery(value != null && value.Length <= maximum, "Invalid checkpoint string.");
            foreach (char c in value)
                RequireRecovery(c >= 32 && c <= 126, "Checkpoint asset names must be printable ASCII.");
            byte[] bytes = Encoding.ASCII.GetBytes(value);
            writer.Write((ushort)bytes.Length); writer.Write(bytes);
        }

        private static string ReadCheckpointString(BinaryReader reader, int maximum)
        {
            int count = reader.ReadUInt16();
            RequireRecovery(count <= maximum, "Checkpoint string is too long.");
            byte[] bytes = reader.ReadBytes(count);
            RequireRecovery(bytes.Length == count, "Truncated checkpoint string.");
            foreach (byte b in bytes) RequireRecovery(b >= 32 && b <= 126, "Invalid checkpoint asset name.");
            return Encoding.ASCII.GetString(bytes);
        }

        private static bool ReadCheckpointBool(BinaryReader reader)
        {
            byte value = reader.ReadByte();
            RequireRecovery(value <= 1, "Invalid checkpoint flag.");
            return value == 1;
        }

        private static byte[] ReadCheckpointBytes(BinaryReader reader, int length)
        {
            RequireRecovery(length >= 0 && length <= MaxRecoveryBytes
                && length <= reader.BaseStream.Length - reader.BaseStream.Position, "Invalid checkpoint byte count.");
            byte[] result = reader.ReadBytes(length);
            RequireRecovery(result.Length == length, "Truncated checkpoint record.");
            return result;
        }

        private string WriteRecoveryStatsRecord(byte[] bytes, int offset, int slot, PlayerRunStats stats, RecoveryPickupRefs refs)
        {
            Func<int, int> storeCardId;
            string equipment = RecoveryRecordRefs.ProjectStatsEquipment(stats.cardItemsText, refs, out storeCardId);
            WriteRunStatsRecord(bytes, offset, slot, stats, false, equipment, storeCardId);
            return equipment;
        }

        private static PlayerRunStats ReadRecoveryStatsRecord(byte[] bytes, int offset, RecoveryPickupRefs refs)
        {
            PlayerRunStats row = ReadRunStatsRecord(bytes, offset);
            if (row != null) RecoveryRecordRefs.ReadEquipment(ref row.cardItemsText, refs, row.cardItems);
            return row;
        }

        private static byte[] EncodeCheckpointPlayer(CheckpointPlayer player, RecoveryPickupRefs refs = null)
        {
            RequireRecovery(player != null && player.identity != Guid.Empty && player.slot <= MaxPeers
                && player.nativeSaveSlot >= SaveManager.SaveSlot.A && player.nativeSaveSlot <= SaveManager.SaveSlot.D
                && player.vitals != null && player.synergies.Count <= 4096, "Invalid checkpoint participant.");
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                // A standalone upload owns its header; a roster entry shares the host checkpoint's catalog.
                if (refs == null) refs = RecoveryPickupRefs.WriteHeader(writer);
                byte[] inventory = EncodeRecoveryInventory(player.inventory, refs);
                ValidateNpcContributionInventory(player.npcContributions, player.identity, player.inventory);
                ValidateCrestRecovery(player.crest, player.inventory, player.identity, 0, 0);
                byte[] vitals = new byte[VitalsRecordSize];
                string equipment = refs.WriteText(player.vitals.equipText);
                WriteVitalsRecord(vitals, 0, player.slot, player.vitals, equipment);
                RequireRecovery(ReadRecoveryVitals(vitals, 0, refs) != null, "Invalid checkpoint life counters.");
                writer.Write(player.identity.ToByteArray()); writer.Write(player.slot); writer.Write((byte)player.nativeSaveSlot);
                writer.Write(inventory.Length); writer.Write(inventory); writer.Write(vitals);
                WriteGunSoulRecovery(writer, player.gunSoul, refs);
                WriteCheckpointStats(writer, player.sessionStats);
                WriteCheckpointStats(writer, player.savedStats);
                List<int> synergies = new List<int>(player.synergies);
                synergies.Sort();
                writer.Write((ushort)synergies.Count);
                foreach (int synergy in synergies)
                {
                    RequireRecovery(synergy >= 0 && synergy <= 1000000, "Invalid saved synergy.");
                    writer.Write(synergy);
                }
                WriteNpcContributions(writer, player.npcContributions, refs);
                WriteNpcTradeJournal(writer, player.npcTransactions, refs);
                WriteNpcShopPersonal(writer, player.shop);
                WriteCrestRecovery(writer, player.crest);
                writer.Write(equipment);
                RequireRecovery(stream.Length <= MaxCheckpointPlayerBytes, "Checkpoint player is too large.");
                return stream.ToArray();
            }
        }

        private static CheckpointPlayer DecodeCheckpointPlayer(byte[] payload, RecoveryPickupRefs refs = null)
        {
            if (payload == null || payload.Length > MaxCheckpointPlayerBytes) return null;
            try
            {
                using (MemoryStream stream = new MemoryStream(payload, false))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8))
                {
                    if (refs == null) refs = RecoveryPickupRefs.ReadHeader(reader);
                    CheckpointPlayer player = new CheckpointPlayer();
                    player.identity = new Guid(ReadCheckpointBytes(reader, 16)); player.slot = reader.ReadByte();
                    player.nativeSaveSlot = (SaveManager.SaveSlot)reader.ReadByte();
                    player.inventory = DecodeRecoveryInventory(ReadCheckpointBytes(reader, reader.ReadInt32()), refs);
                    RequireRecovery(player.inventory != null, "Invalid checkpoint player inventory.");
                    byte[] vitals = ReadCheckpointBytes(reader, VitalsRecordSize);
                    RequireRecovery(vitals[0] == player.slot, "Checkpoint life record has the wrong owner.");
                    player.vitals = ReadRecoveryVitals(vitals, 0, refs);
                    RequireRecovery(player.vitals != null, "Invalid checkpoint life counters.");
                    player.gunSoul = ReadGunSoulRecovery(reader, refs);
                    player.sessionStats = ReadCheckpointStats(reader); player.savedStats = ReadCheckpointStats(reader);
                    int count = reader.ReadUInt16();
                    RequireRecovery(count <= 4096, "Too many saved synergies.");
                    for (int i = 0; i < count; i++)
                        RequireRecovery(player.synergies.Add(reader.ReadInt32()), "Duplicate saved synergy.");
                    player.npcContributions.AddRange(ReadNpcContributions(reader, refs));
                    player.npcTransactions = ReadNpcTradeJournal(reader, refs);
                    if (stream.Position < stream.Length) player.shop = ReadNpcShopPersonal(reader);
                    player.crest = ReadCrestRecovery(reader);
                    player.vitals.equipText = ReadRecoveryEquipmentText(reader, player.inventory, refs);
                    RequireRecovery(stream.Position == stream.Length, "Unexpected checkpoint player suffix.");
                    EncodeCheckpointPlayer(player, refs);
                    return player;
                }
            }
            catch (InvalidDataException) { return null; }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private CheckpointPlayer CaptureCheckpointPlayer(bool newRun)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            CheckpointPlayer result = new CheckpointPlayer();
            result.identity = participantId; result.slot = IsClient ? mySlot : (byte)0;
            result.nativeSaveSlot = SaveManager.CurrentSaveSlot;
            result.inventory = newRun ? CaptureRecoveryInventory(player)
                : CaptureCrestRecoveryInventory(player, out result.crest);
            result.shop = CaptureNpcShopPersonal(player);
            if (newRun)
            {
                result.shop.stealChance = 1f; result.shop.stolen = 0;
                result.shop.empty = result.shop.thief = false;
            }
            if (!newRun)
            {
                result.npcContributions.AddRange(CaptureNpcContributions(result.inventory));
                result.npcTransactions = CaptureLocalNpcTrades();
            }
            result.gunSoul = CaptureGunSoulRecovery(player, CaptureGunSoulPersonalSequence());
            PixelCollider hitbox = player.specRigidbody.HitboxPixelCollider;
            result.vitals = new PlayerVitals {
                sequence = Math.Max(1u, newRun ? 1u : localVitals.sequence + 1),
                health = player.healthHaver.GetCurrentHealth(), maximum = player.healthHaver.GetMaxHealth(),
                armor = player.healthHaver.Armor, flags = (byte)(!newRun && localDowned ? 1 : 0),
                damageTaken = newRun ? 0d : localVitals.damageTaken,
                armorLost = newRun ? 0d : localVitals.armorLost, deaths = newRun ? 0 : localVitals.deaths,
                hitboxOffset = hitbox.UnitCenter - (Vector2)player.transform.position, hitboxSize = hitbox.UnitDimensions
            };
            if (!newRun) localVitals.sequence = result.vitals.sequence;
            GameStatsManager stats = GameStatsManager.Instance;
            result.sessionStats = CopyNativeStats((GameStats)NativeSessionStats.GetValue(stats));
            result.savedStats = CopyNativeStats((GameStats)NativeSavedStats.GetValue(stats));
            foreach (int synergy in (HashSet<int>)NativeSessionSynergies.GetValue(stats)) result.synergies.Add(synergy);
            EncodeCheckpointPlayer(result);
            return result;
        }

        private static void RestoreCheckpointNativeStats(CheckpointPlayer player)
        {
            GameStatsManager stats = GameStatsManager.Instance;
            // Native AssignMidGameSavedSessionStats adds; a retry must replace, never add twice.
            NativeSessionStats.SetValue(stats, CopyNativeStats(player.sessionStats));
            NativeSavedStats.SetValue(stats, CopyNativeStats(player.savedStats));
            NativeSessionSynergies.SetValue(stats, new HashSet<int>(player.synergies));
        }

        private static CheckpointNativeContext CaptureCheckpointNativeContext()
        {
            GameManager gm = GameManager.Instance;
            GameStatsManager stats = GameStatsManager.Instance;
            CheckpointNativeContext context = new CheckpointNativeContext();
            context.mode = (int)gm.CurrentGameMode; context.shortcut = gm.LastShortcutFloorLoaded;
            context.turbo = stats.isTurboMode; context.rainbow = stats.rainbowRunToggled;
            context.injectedFlow = gm.InjectedFlowPath ?? "";
            context.shop = BaseShopController.GetStaticShopDataForMidGameSave();
            context.run = new RunData {
                SpawnAngryToadie = gm.RunData != null && gm.RunData.SpawnAngryToadie,
                AgdInjectionRunCounts = gm.RunData != null && gm.RunData.AgdInjectionRunCounts != null
                    ? (int[])gm.RunData.AgdInjectionRunCounts.Clone() : new int[0]
            };
            context.generationStats = new GameStats();
            foreach (TrackedStats key in Enum.GetValues(typeof(TrackedStats)))
                context.generationStats.SetStat(key, stats.GetPlayerStatValue(key));
            foreach (GungeonFlags flag in stats.m_flags) context.flags.Add(flag);
            // P5-9：神龛元状态（Beholster 上交掩码 + 各神龛累计次数 + Cleanse 用过的房间）。
            // 台账是插件实例字段，而本函数是 static（checkpoint 捕获族的既有形状）⇒ 走 `Instance`。
            context.shrine = Instance != null ? Instance.ShrineMetaForCheckpoint() : new ShrineMeta();
            return context;
        }

        private static void WriteCheckpointNativeContext(BinaryWriter writer, CheckpointNativeContext context)
        {
            RequireRecovery(context != null && Enum.IsDefined(typeof(GameManager.GameMode), context.mode)
                && context.shortcut >= 0 && context.shortcut <= 100 && context.run != null && context.shop != null,
                "Invalid native run context.");
            writer.Write(context.mode); writer.Write(context.shortcut);
            writer.Write(context.turbo); writer.Write(context.rainbow);
            WriteCheckpointString(writer, context.injectedFlow, 256);
            writer.Write(context.run.SpawnAngryToadie);
            int[] counts = context.run.AgdInjectionRunCounts ?? new int[0];
            RequireRecovery(counts.Length <= 4096, "Too many enemy injection counters.");
            writer.Write((ushort)counts.Length);
            foreach (int count in counts)
            {
                RequireRecovery(count >= 0 && count <= 1000000, "Invalid enemy injection counter.");
                writer.Write(count);
            }
            RequireRecovery(IsFinite(context.shop.MainShopkeepStealChance) && context.shop.MainShopkeepStealChance >= 0f
                && context.shop.MainShopkeepStealChance <= 1f && context.shop.MainShopkeepItemsStolen >= 0,
                "Invalid shop checkpoint.");
            writer.Write(context.shop.MainShopkeepStealChance); writer.Write(context.shop.MainShopkeepItemsStolen);
            writer.Write(context.shop.EmptyFutureShops); writer.Write(context.shop.HasDroppedSerJunkan);
            WriteCheckpointStats(writer, context.generationStats);
            List<GungeonFlags> flags = new List<GungeonFlags>(context.flags);
            flags.Sort();
            RequireRecovery(flags.Count <= 4096, "Too many generation flags.");
            writer.Write((ushort)flags.Count);
            foreach (GungeonFlags flag in flags)
            {
                RequireRecovery(Enum.IsDefined(typeof(GungeonFlags), flag), "Invalid generation flag.");
                writer.Write((int)flag);
            }
            // P5-9：神龛元状态块（`ShrineMeta.Write` 自带逐字段校验，读侧同序）。
            ShrineMeta.Write(writer, context.shrine ?? new ShrineMeta());
        }

        private static CheckpointNativeContext ReadCheckpointNativeContext(BinaryReader reader)
        {
            CheckpointNativeContext context = new CheckpointNativeContext();
            context.mode = reader.ReadInt32(); context.shortcut = reader.ReadInt32();
            context.turbo = ReadCheckpointBool(reader); context.rainbow = ReadCheckpointBool(reader);
            context.injectedFlow = ReadCheckpointString(reader, 256);
            context.run = new RunData();
            context.run.SpawnAngryToadie = ReadCheckpointBool(reader);
            int count = reader.ReadUInt16();
            RequireRecovery(count <= 4096, "Too many enemy injection counters.");
            context.run.AgdInjectionRunCounts = new int[count];
            for (int i = 0; i < count; i++) context.run.AgdInjectionRunCounts[i] = reader.ReadInt32();
            context.shop = new MidGameStaticShopData();
            context.shop.MainShopkeepStealChance = reader.ReadSingle();
            context.shop.MainShopkeepItemsStolen = reader.ReadInt32();
            context.shop.EmptyFutureShops = ReadCheckpointBool(reader);
            context.shop.HasDroppedSerJunkan = ReadCheckpointBool(reader);
            context.generationStats = ReadCheckpointStats(reader);
            count = reader.ReadUInt16();
            RequireRecovery(count <= 4096, "Too many generation flags.");
            for (int i = 0; i < count; i++)
                RequireRecovery(context.flags.Add((GungeonFlags)reader.ReadInt32()), "Duplicate generation flag.");
            // P5-9：神龛元状态块（与 `WriteCheckpointNativeContext` 同序；格式不符抛异常 ⇒ 明确拒绝，不半解码）。
            context.shrine = ShrineMeta.Read(reader);
            return context;
        }

        // Optional KEY1 before LBR1/DIF1: HCP 19/20 without a key ledger still decode.
        // The barrier captures the departing floor. BeginHostFloor advances the imported
        // ledger exactly once, retiring its per-floor receipts but retaining the balance.
        private const uint SharedKeyCheckpointMagic = 0x3159454Bu;

        private static void WriteSharedKeyCheckpoint(BinaryWriter writer, SharedKeyCheckpoint keys)
        {
            writer.Write(SharedKeyCheckpointMagic);
            writer.Write(keys.RunId.ToByteArray());
            writer.Write(keys.FloorGeneration); writer.Write(keys.SharedKeyCount);
            writer.Write(keys.Version); writer.Write(keys.LastToken); writer.Write(keys.OublietteWaiverUsed);
            writer.Write(keys.Pickups.Length); writer.Write(keys.Purchases.Length); writer.Write(keys.Settled.Length);
            foreach (int pickup in keys.Pickups) writer.Write(pickup);
            foreach (SharedKeyPurchase purchase in keys.Purchases)
            {
                writer.Write(purchase.PlayerId.ToByteArray());
                writer.Write(purchase.ShopId); writer.Write(purchase.SlotIndex); writer.Write(purchase.StockGen);
            }
            foreach (SharedKeyTxOutcome tx in keys.Settled)
            {
                writer.Write(tx.PlayerId.ToByteArray());
                writer.Write(tx.TxId); writer.Write(tx.TargetId); writer.Write(tx.Token); writer.Write(tx.Version);
                writer.Write(tx.ReservedCost); writer.Write(tx.Balance);
                writer.Write((byte)tx.Phase); writer.Write((byte)tx.Category); writer.Write((byte)tx.Reason);
            }
        }

        private static SharedKeyCheckpoint ReadSharedKeyCheckpoint(BinaryReader reader, long optionalEnd, int destination)
        {
            RequireRecovery(reader.ReadUInt32() == SharedKeyCheckpointMagic, "Invalid shared key checkpoint tag.");
            SharedKeyCheckpoint keys = new SharedKeyCheckpoint {
                RunId = new Guid(ReadCheckpointBytes(reader, 16)),
                FloorGeneration = reader.ReadInt32(), SharedKeyCount = reader.ReadInt32(),
                Version = reader.ReadInt64(), LastToken = reader.ReadInt64(), OublietteWaiverUsed = ReadCheckpointBool(reader)
            };
            int pickups = reader.ReadInt32(), purchases = reader.ReadInt32(), settled = reader.ReadInt32();
            RequireRecovery(keys.FloorGeneration >= 1 && keys.FloorGeneration <= destination
                && keys.FloorGeneration >= destination - 1 && keys.Version != long.MaxValue
                && pickups >= 0 && purchases >= 0 && settled >= 0
                && 4L * pickups + 28L * purchases + 59L * settled <= optionalEnd - reader.BaseStream.Position,
                "Invalid shared key checkpoint floor or record sizes.");
            keys.Pickups = new int[pickups];
            keys.Purchases = new SharedKeyPurchase[purchases];
            keys.Settled = new SharedKeyTxOutcome[settled];
            for (int i = 0; i < pickups; i++) keys.Pickups[i] = reader.ReadInt32();
            for (int i = 0; i < purchases; i++)
            {
                SharedKeyPurchase purchase = new SharedKeyPurchase {
                    PlayerId = new Guid(ReadCheckpointBytes(reader, 16)), ShopId = reader.ReadInt32(),
                    SlotIndex = reader.ReadInt32(), StockGen = reader.ReadInt32()
                };
                RequireRecovery(purchase.PlayerId != Guid.Empty && purchase.SlotIndex >= 0 && purchase.StockGen >= 0,
                    "Invalid shared key purchase.");
                keys.Purchases[i] = purchase;
            }
            for (int i = 0; i < settled; i++)
            {
                SharedKeyTxOutcome tx = new SharedKeyTxOutcome {
                    PlayerId = new Guid(ReadCheckpointBytes(reader, 16)),
                    TxId = reader.ReadInt64(), TargetId = reader.ReadInt64(), Token = reader.ReadInt64(),
                    Version = reader.ReadInt64(), ReservedCost = reader.ReadInt32(), Balance = reader.ReadInt32(),
                    Phase = (SharedKeyPhase)reader.ReadByte(), Category = (SharedKeyCategory)reader.ReadByte(),
                    Reason = (SharedKeyReason)reader.ReadByte()
                };
                RequireRecovery(tx.ReservedCost >= 0 && tx.Category <= SharedKeyCategory.Direct
                    && tx.Reason <= SharedKeyReason.OublietteWaiver, "Invalid shared key receipt.");
                keys.Settled[i] = tx;
            }
            // Reuse the ledger's version, token and settled-transaction invariants without mutating live state.
            new SharedKeyLedger().ImportCheckpoint(keys);
            return keys;
        }

        private static byte[] EncodeHostCheckpoint(HostCheckpoint checkpoint, RecoveryPickupRefs refs = null)
        {
            ValidateNpcTradeCheckpoint(checkpoint);
            RequireRecovery(checkpoint != null && checkpoint.id != Guid.Empty && checkpoint.host != Guid.Empty
                && checkpoint.epoch != 0 && checkpoint.hostSeed >= 0 && checkpoint.created > 0
                && checkpoint.created <= DateTime.MaxValue.Ticks && checkpoint.floor != null
                && checkpoint.floor.epoch == checkpoint.epoch && checkpoint.floor.generation > 0
                && checkpoint.floor.generation <= ushort.MaxValue && checkpoint.floor.seed >= 0
                && checkpoint.floor.nextIndex >= 0 && checkpoint.floor.nextIndex <= 100
                && BossRushRoutes.ValidDestination(checkpoint.floor.bossRushMode,
                    checkpoint.floor.nextIndex, checkpoint.floor.scene)
                && ValidPastRoute(checkpoint.floor)
                && ValidShortcutRoute(checkpoint.floor)
                && checkpoint.players.Count >= 1 && checkpoint.players.Count <= MaxPeers + 1
                && checkpoint.players.ContainsKey(0) && checkpoint.players[0].identity == checkpoint.host,
                "Invalid host checkpoint header.");
            HashSet<Guid> identities = new HashSet<Guid>();
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                if (refs == null) refs = RecoveryPickupRefs.WriteHeader(writer);
                writer.Write(checkpoint.id.ToByteArray()); writer.Write(checkpoint.host.ToByteArray());
                writer.Write(checkpoint.created); writer.Write(checkpoint.ended);
                writer.Write(checkpoint.epoch); writer.Write(checkpoint.hostSeed); writer.Write(checkpoint.layout);
                // R3: the income ledger rides with the same checkpoint, so a
                // continuation restores wallet vintage and income watermark
                // together; BeginHostContinuation then opens a new branch.
                writer.Write(checkpoint.incomeBranch.ToByteArray());
                writer.Write(checkpoint.incomeCommit); writer.Write(checkpoint.incomeCumulative);
                writer.Write(checkpoint.floor.generation); writer.Write(checkpoint.floor.seed);
                writer.Write(checkpoint.floor.nextIndex); WriteCheckpointString(writer, checkpoint.floor.scene, 96);
                writer.Write(checkpoint.floor.bossRushMode);
                writer.Write(checkpoint.floor.pastMode);
                writer.Write(checkpoint.floor.arkReset);
                writer.Write(checkpoint.floor.shortcutFloor);
                writer.Write(checkpoint.floor.firstShortcutFloor);
                RequireRecovery(checkpoint.floor.scene.Length > 0, "Missing checkpoint destination.");
                if (!string.IsNullOrEmpty(checkpoint.floor.customFloorKey))
                {
                    RequireRecovery(CompatCustomFloorCatalog.IsValidKey(checkpoint.floor.customFloorKey)
                        && CompatCustomFloorCatalog.IsValidLocalScene(checkpoint.floor.scene)
                        && checkpoint.floor.bossRushMode == 0 && checkpoint.floor.pastMode == 0
                        && checkpoint.floor.arkReset == 0 && checkpoint.floor.shortcutFloor == 0,
                        "Invalid custom floor checkpoint destination.");
                }
                else
                {
                    foreach (char c in checkpoint.floor.scene)
                        RequireRecovery(char.IsLetterOrDigit(c) || c == '_', "Invalid checkpoint destination.");
                }
                RequireRecovery(checkpoint.floor.scene != ResourcefulRatScene
                    || ValidRatSolution(checkpoint.floor.ratSolution), "Missing resourceful rat solution.");
                if (checkpoint.floor.scene == ResourcefulRatScene)
                    writer.Write(checkpoint.floor.ratSolution);
                WriteCheckpointNativeContext(writer, checkpoint.native);
                writer.Write((byte)checkpoint.players.Count);
                string[] cardText = refs.Stamped ? new string[MaxPeers + 1] : null;
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    CheckpointPlayer player;
                    if (!checkpoint.players.TryGetValue(slot, out player)) continue;
                    RequireRecovery(player.slot == slot && identities.Add(player.identity)
                        && checkpoint.stats.ContainsKey(slot) && checkpoint.stats[slot] != null
                        && checkpoint.lives.ContainsKey(slot) && checkpoint.lives[slot] != null,
                        "Inconsistent checkpoint roster.");
                    ValidateNpcCheckpoint(player, checkpoint.epoch, checkpoint.floor.generation);
                    if (player.crest != null)
                        foreach (CrestOfferingFrame frame in player.crest.transactions)
                            RequireRecovery(frame.epoch == checkpoint.epoch && frame.floor <= checkpoint.floor.generation,
                                "Crest transaction does not belong to the checkpoint world.");
                    byte[] bytes = EncodeCheckpointPlayer(player, refs);
                    writer.Write(bytes.Length); writer.Write(bytes);
                    // 记录宽度跟着 `StatsRecordSize` 走：§11.89 把统计记录从 32 加到 36 之后，
                    // 这里写死的 `new byte[32]` 会让 `WriteRunStatsRecord` 直接抛
                    // "Destination array was not long enough"（实测 `r1-20260918-033504-517`：
                    // lifecycle 场景每次冻结结算都抛，四端 `infra=INVALID`）。
                    byte[] stats = new byte[StatsRecordSize];
                    string projected = Instance.WriteRecoveryStatsRecord(stats, 0, slot, checkpoint.stats[slot], refs);
                    if (cardText != null) cardText[slot] = projected;
                    RequireRecovery(ReadRecoveryStatsRecord(stats, 0, refs) != null, "Invalid cooperative statistics.");
                    writer.Write(stats);
                    CoopLife life = checkpoint.lives[slot];
                    RequireRecovery(life.identity == player.identity && life.deaths >= 0 && life.revivedDeaths >= 0
                        && life.revivedDeaths <= life.deaths && life.reviveFloor >= 0
                        && life.reviveFloor <= checkpoint.floor.generation, "Invalid cooperative life checkpoint.");
                    writer.Write(life.deaths); writer.Write(life.revivedDeaths); writer.Write(life.reviveFloor);
                    writer.Write(life.downed);
                }
                WriteNpcTradeJournal(writer, checkpoint.npcTransactions, refs);
                writer.Write((byte)checkpoint.stats.Count);
                foreach (var entry in checkpoint.stats)
                {
                    writer.Write((byte)entry.Key);
                    writer.Write(cardText == null ? entry.Value.cardItemsText ?? "" : cardText[entry.Key]);
                }
                if (!string.IsNullOrEmpty(checkpoint.floor.customFloorKey))
                {
                    writer.Write(0x314B4643u); // "CFK1"
                    WriteCheckpointString(writer, checkpoint.floor.customFloorKey, CompatCustomFloorCatalog.MaxKeyBytes);
                }
                if (checkpoint.sharedKeys != null) WriteSharedKeyCheckpoint(writer, checkpoint.sharedKeys);
                if (checkpoint.lobbyRules != 3)
                {
                    writer.Write(0x3152424Cu); // "LBR1"
                    writer.Write(checkpoint.lobbyRules);
                }
                DifficultyContinuationWire.WriteDif1Block(writer, checkpoint.DifficultyRules);
                RequireRecovery(stream.Length <= MaxRecoveryBytes, "Host checkpoint is too large.");
                return stream.ToArray();
            }
        }

        // Raw 0x0E transfers always use the current layout. Only a versioned disk file can migrate.
        private static HostCheckpoint DecodeHostCheckpoint(byte[] payload)
        {
            return DecodeHostCheckpointBody(payload, HostCheckpointFormatVersion);
        }

        private static HostCheckpoint DecodeHostCheckpointBody(byte[] payload, ushort version)
        {
            if (payload == null || payload.Length > MaxRecoveryBytes) return null;
            bool legacy = version == 16 || version == 17 || version == 18;
            if (!legacy && version != HostCheckpointFormatVersion && version != HostCheckpointStableFormatVersion) return null;
            try
            {
                using (MemoryStream stream = new MemoryStream(payload, false))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8))
                {
                    RecoveryPickupRefs refs = RecoveryPickupRefs.ReadHeader(reader);
                    HostCheckpoint checkpoint = new HostCheckpoint();
                    checkpoint.id = new Guid(ReadCheckpointBytes(reader, 16));
                    checkpoint.host = new Guid(ReadCheckpointBytes(reader, 16));
                    checkpoint.created = reader.ReadInt64(); checkpoint.ended = ReadCheckpointBool(reader);
                    checkpoint.epoch = reader.ReadUInt32(); checkpoint.hostSeed = reader.ReadInt32();
                    checkpoint.layout = reader.ReadUInt32();
                    checkpoint.incomeBranch = new Guid(ReadCheckpointBytes(reader, 16));
                    checkpoint.incomeCommit = reader.ReadUInt64();
                    checkpoint.incomeCumulative = reader.ReadInt64();
                    RequireRecovery(checkpoint.incomeBranch != Guid.Empty && checkpoint.incomeCumulative >= 0L,
                        "Invalid checkpoint income ledger.");
                    checkpoint.floor = new FloorDescriptor {
                        epoch = checkpoint.epoch, generation = reader.ReadInt32(), seed = reader.ReadInt32(),
                        nextIndex = reader.ReadInt32(), scene = ReadCheckpointString(reader, 96),
                        bossRushMode = reader.ReadByte(), pastMode = reader.ReadByte(), arkReset = reader.ReadByte(),
                        shortcutFloor = reader.ReadByte(), firstShortcutFloor = ReadCheckpointBool(reader)
                    };
                    if (checkpoint.floor.scene == ResourcefulRatScene)
                    {
                        checkpoint.floor.ratSolution = reader.ReadBytes(RatSolutionBytes);
                        RequireRecovery(checkpoint.floor.ratSolution.Length == RatSolutionBytes,
                            "Truncated resourceful rat solution.");
                        RequireRecovery(ValidRatSolution(checkpoint.floor.ratSolution), "Invalid resourceful rat solution.");
                    }
                    checkpoint.native = ReadCheckpointNativeContext(reader);
                    int count = reader.ReadByte();
                    RequireRecovery(count >= 1 && count <= MaxPeers + 1, "Invalid checkpoint roster size.");
                    for (int i = 0; i < count; i++)
                    {
                        CheckpointPlayer player = DecodeCheckpointPlayer(ReadCheckpointBytes(reader, reader.ReadInt32()), refs);
                        RequireRecovery(player != null && !checkpoint.players.ContainsKey(player.slot),
                            "Invalid or duplicate checkpoint player.");
                        checkpoint.players.Add(player.slot, player);
                        byte[] stats = ReadCheckpointBytes(reader, StatsRecordSize);
                        RequireRecovery(stats[0] == player.slot, "Statistics belong to a different slot.");
                        checkpoint.stats.Add(player.slot, ReadRecoveryStatsRecord(stats, 0, refs));
                        checkpoint.lives.Add(player.slot, new CoopLife {
                            identity = player.identity, deaths = reader.ReadInt32(), revivedDeaths = reader.ReadInt32(),
                            reviveFloor = reader.ReadInt32(), downed = ReadCheckpointBool(reader)
                        });
                    }
                    checkpoint.npcTransactions = ReadNpcTradeJournal(reader, refs);
                    if (refs.Stamped || stream.Position < stream.Length)
                    {
                        int equipmentCount = reader.ReadByte();
                        RequireRecovery(equipmentCount == checkpoint.stats.Count, "Invalid checkpoint equipment count.");
                        var slots = new HashSet<int>();
                        for (int index = 0; index < equipmentCount; index++)
                        {
                            int slot = reader.ReadByte();
                            RequireRecovery(checkpoint.stats.ContainsKey(slot) && slots.Add(slot),
                                "Invalid checkpoint equipment owner.");
                            ApplyCardItemsText(checkpoint.stats[slot], refs.ReadText(reader.ReadString()));
                        }
                    }
                    else
                        foreach (var entry in checkpoint.stats)
                            ApplyCardItemsText(entry.Value, checkpoint.players[entry.Key].vitals.equipText);
                    long optionalEnd = stream.Length - (legacy ? 0 : DifficultyContinuationWire.Dif1BlockLength);
                    if (stream.Position < optionalEnd && BitConverter.ToUInt32(payload, (int)stream.Position) == 0x314B4643u)
                    {
                        reader.ReadUInt32(); // CFK1
                        checkpoint.floor.customFloorKey = ReadCheckpointString(reader, CompatCustomFloorCatalog.MaxKeyBytes);
                        RequireRecovery(CompatCustomFloorCatalog.IsValidKey(checkpoint.floor.customFloorKey),
                            "Invalid host checkpoint custom floor key.");
                    }
                    if (!legacy && optionalEnd - stream.Position >= 4
                        && BitConverter.ToUInt32(payload, (int)stream.Position) == SharedKeyCheckpointMagic)
                        checkpoint.sharedKeys = ReadSharedKeyCheckpoint(reader, optionalEnd, checkpoint.floor.generation);
                    if (stream.Position < optionalEnd)
                    {
                        RequireRecovery(reader.ReadUInt32() == 0x3152424Cu, "Invalid host checkpoint tail.");
                        checkpoint.lobbyRules = reader.ReadByte();
                        RequireRecovery(checkpoint.lobbyRules < 3, "Invalid host checkpoint lobby rules.");
                    }
                    if (legacy)
                    {
                        checkpoint.DifficultyRules = DifficultyContinuationWire.CreateLegacyMigratedRules(count, checkpoint.native.rainbow);
                        checkpoint.DifficultyRules.SetFlag(RunDifficultyRules.FlagTurbo, checkpoint.native.turbo);
                        checkpoint.DifficultyMigratedFromLegacy = true;
                    }
                    else
                    {
                        string reason;
                        if (!DifficultyContinuationWire.TryReadDif1Block(reader, out checkpoint.DifficultyRules, out reason))
                            return null;
                    }
                    checkpoint.floor.difficultyRules = checkpoint.DifficultyRules;
                    checkpoint.floor.rainbow = checkpoint.native.rainbow = checkpoint.DifficultyRules.HasFlag(RunDifficultyRules.FlagRainbow);
                    checkpoint.floor.noFriendlyGoopDamage = (checkpoint.lobbyRules & 2) == 0;
                    RequireRecovery(stream.Position == stream.Length, "Unexpected host checkpoint suffix.");
                    EncodeHostCheckpoint(checkpoint, refs);
                    return checkpoint;
                }
            }
            catch (InvalidDataException) { return null; }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private sealed class LayoutRoomText : IComparable<LayoutRoomText>, IComparable
        {
            public char[] chars;
            public int length;

            public int CompareTo(LayoutRoomText other)
            {
                int shared = Math.Min(length, other.length);
                for (int index = 0; index < shared; index++)
                    if (chars[index] != other.chars[index]) return chars[index] - other.chars[index];
                return length.CompareTo(other.length);
            }

            int IComparable.CompareTo(object other) { return CompareTo((LayoutRoomText)other); }

            public void Append(string value)
            {
                value.CopyTo(0, chars, length, value.Length);
                length += value.Length;
            }

            public void AppendNumber(int value, string negativeSign)
            {
                if (value < 0) Append(negativeSign);
                uint magnitude = value < 0 ? (uint)-(long)value : (uint)value;
                int start = length;
                do
                {
                    chars[length++] = (char)('0' + magnitude % 10);
                    magnitude /= 10;
                } while (magnitude != 0);
                for (int end = length - 1; start < end; start++, end--)
                {
                    char digit = chars[start];
                    chars[start] = chars[end];
                    chars[end] = digit;
                }
                chars[length++] = ',';
            }
        }

        private static readonly string[] layoutCategoryNames = Enum.GetNames(typeof(PrototypeDungeonRoom.RoomCategory));
        private static LayoutRoomText[] layoutRoomBuffers = new LayoutRoomText[0];
        private static LayoutRoomText[] layoutRoomTexts = new LayoutRoomText[0];
        private static byte[] layoutRoomBytes = new byte[0];

        private static uint CheckpointLayoutHash()
        {
            List<RoomHandler> rooms = GameManager.Instance.Dungeon.data.rooms;
            if (layoutRoomTexts.Length < rooms.Count)
            {
                layoutRoomTexts = new LayoutRoomText[rooms.Count];
                Array.Resize(ref layoutRoomBuffers, rooms.Count);
            }
            string negativeSign = CultureInfo.CurrentCulture.NumberFormat.NegativeSign;
            int longest = 0;
            for (int index = 0; index < rooms.Count; index++)
            {
                RoomHandler room = rooms[index];
                string name = room.GetRoomName() ?? "";
                int category = (int)room.area.PrototypeRoomCategory;
                string categoryName = (uint)category < (uint)layoutCategoryNames.Length ? layoutCategoryNames[category] : null;
                int capacity = 45 + negativeSign.Length * 4 + (categoryName == null ? 10 + negativeSign.Length : categoryName.Length) + name.Length;
                LayoutRoomText text = layoutRoomBuffers[index];
                if (text == null) text = layoutRoomBuffers[index] = new LayoutRoomText();
                if (text.chars == null || text.chars.Length < capacity) text.chars = new char[Math.Max(128, capacity)];
                text.length = 0;
                text.AppendNumber(room.area.basePosition.x, negativeSign);
                text.AppendNumber(room.area.basePosition.y, negativeSign);
                text.AppendNumber(room.area.dimensions.x, negativeSign);
                text.AppendNumber(room.area.dimensions.y, negativeSign);
                if (categoryName == null) text.AppendNumber(category, negativeSign);
                else { text.Append(categoryName); text.chars[text.length++] = ','; }
                text.Append(name);
                layoutRoomTexts[index] = text;
                longest = Math.Max(longest, text.length);
            }
            Array.Sort(layoutRoomTexts, 0, rooms.Count);
            int byteCapacity = Encoding.UTF8.GetMaxByteCount(longest);
            if (layoutRoomBytes.Length < byteCapacity) layoutRoomBytes = new byte[byteCapacity];
            uint hash = 2166136261;
            for (int roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
            {
                if (roomIndex > 0) hash = unchecked((hash ^ (byte)'|') * 16777619);
                LayoutRoomText text = layoutRoomTexts[roomIndex];
                int byteCount = Encoding.UTF8.GetBytes(text.chars, 0, text.length, layoutRoomBytes, 0);
                for (int byteIndex = 0; byteIndex < byteCount; byteIndex++)
                    hash = unchecked((hash ^ layoutRoomBytes[byteIndex]) * 16777619);
            }
            return hash == 0 ? 1u : hash;
        }
    }
}
