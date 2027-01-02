using System;
using EtgMultiplayer;
#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
#endif

namespace EtgMultiplayerMod
{
    public static class DifficultyScalingPolicy
    {
        public static float ComputeScaledHealthMaximum(float baseMaxHealth, float levelHealthMultiplier,
            float playerScale, bool isBoss, bool isJammed, bool isSimpleHealth, RunDifficultyRules rules)
        {
            if (isSimpleHealth || baseMaxHealth <= 0f) return baseMaxHealth;
            float scaled = baseMaxHealth * levelHealthMultiplier * playerScale;
            if (!isJammed) scaled *= (isBoss ? rules.BossHpBps : rules.MobHpBps) / 10000f;
            return scaled;
        }

        public static float ComputeScaledBossDpsCap(float levelBossDpsCap, float existingBossDpsCap,
            int playerCount, RunDifficultyRules rules)
        {
            if (existingBossDpsCap <= 0f || levelBossDpsCap <= 0f) return existingBossDpsCap;
            return levelBossDpsCap * RunDifficultyRules.GetBossDpsCapScale(playerCount,
                rules.HasFlag(RunDifficultyRules.FlagScaleByPlayers));
        }

        public static float ComputeMobMoveSpeedScale(bool isBoss, bool isJammed, RunDifficultyRules rules)
        {
            return isBoss || isJammed ? 1f : rules.MobMoveBps / 10000f;
        }

        public static float ComputeMobAttackRateScale(bool isBoss, bool isJammed, RunDifficultyRules rules)
        {
            return isBoss || isJammed ? 1f : rules.MobAttackRateBps / 10000f;
        }

        public static float ComputeEffectiveJamChance(float baseChance, bool isBoss, bool eligibleForBossJam,
            RunDifficultyRules rules)
        {
            float chance = Math.Min(1f, Math.Max(0f, baseChance));
            if (!isBoss) chance += rules.MobJamPp / 100f;
            else if (eligibleForBossJam && AllowsBossJamExtras(rules))
            {
                if (ShouldForceJamBoss(eligibleForBossJam, rules)) return 1f;
                chance += rules.BossJamPp / 100f;
            }
            return Math.Min(1f, Math.Max(0f, chance));
        }

        public static bool AllowsBossJamExtras(RunDifficultyRules rules)
        {
            return !rules.HasFlag(RunDifficultyRules.FlagTurbo) && rules.ChallengeMode == 0;
        }

        public static bool ShouldForceJamBoss(bool eligibleForBossJam, RunDifficultyRules rules)
        {
            return eligibleForBossJam && AllowsBossJamExtras(rules)
                && (rules.HasFlag(RunDifficultyRules.FlagForceJamEligibleBoss)
                || rules.BossJamPp >= 100);
        }
    }
}

#if !ETGM_DIFFICULTY_OFFLINE_TEST
namespace EtgMultiplayer
{
    using EtgMultiplayerMod;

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

        private readonly EtgMultiplayer.HostCheckpointCodecAndState checkpointCodecAndState = new EtgMultiplayer.HostCheckpointCodecAndState();
        private RunFloorDifficultySelectionCore runFloorDifficulty { get { return checkpointCodecAndState.RunFloorDifficulty; } }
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
            checkpointCodecAndState.LockRun(startingMemberCount, rules);
        }

        private RunDifficultyRules LockOrGetFloorDifficulty(uint epoch, uint generation)
        {
            RunDifficultyRules rules;
            if (checkpointCodecAndState.TrySelectFloor(epoch, generation, out rules)) return rules;
            return checkpointCodecAndState.FreezeFloor(epoch, generation, CountAuthoritativeFloorParticipants());
        }

        private void ClearPendingFloorDifficulty() { checkpointCodecAndState.ClearPendingFloor(); }

        private void ApplyAuthoritativeFloorDifficulty(RunDifficultyRules rules)
        {
            checkpointCodecAndState.ApplyAuthoritativeFloor(rules, currentFloorDescriptor);
        }

        internal void ApplyContinuationRunDifficulty(RunDifficultyRules rules, bool migratedFromLegacy)
        {
            checkpointCodecAndState.RestoreContinuation(rules, migratedFromLegacy);
            lobbyReadiness.ResumeRun(rules);
        }

        internal void ResetRunDifficultyState() { checkpointCodecAndState.ResetRun(); }

        private const int MaxCheckpointPlayerBytes = EtgMultiplayer.HostCheckpointCodecAndState.MaxCheckpointPlayerBytes;
        internal const int CheckpointMaxRecoveryBytes = MaxRecoveryBytes;
        internal const string CheckpointResourcefulRatScene = ResourcefulRatScene;
        internal const int CheckpointRatSolutionBytes = RatSolutionBytes;
        internal const ushort CheckpointCurrentFormat = HostCheckpointFormatVersion;
        internal const ushort CheckpointStableFormat = HostCheckpointStableFormatVersion;
        private static System.Reflection.FieldInfo NativeSessionStats { get { return EtgMultiplayer.HostCheckpointCodecAndState.NativeSessionStats; } }
        internal static bool CheckpointValidPastRoute(FloorDescriptor floor) { return ValidPastRoute(floor); }
        internal static bool CheckpointValidShortcutRoute(FloorDescriptor floor) { return ValidShortcutRoute(floor); }
        internal static bool CheckpointValidRatSolution(byte[] solution) { return ValidRatSolution(solution); }

        private sealed class CheckpointPlayer : EtgMultiplayer.HostCheckpointCodecAndState.IPlayer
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

            public CheckpointPlayer() { }

            System.Guid EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.identity { get { return identity; } set { identity = value; } }
            byte EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.slot { get { return slot; } set { slot = value; } }
            SaveManager.SaveSlot EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.nativeSaveSlot { get { return nativeSaveSlot; } set { nativeSaveSlot = value; } }
            GameStats EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.sessionStats { get { return sessionStats; } set { sessionStats = value; } }
            GameStats EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.savedStats { get { return savedStats; } set { savedStats = value; } }
            System.Collections.Generic.HashSet<int> EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.synergies { get { return synergies; } }
            bool EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.HasVitals { get { return vitals != null; } }

            byte[] EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.EncodeInventory(RecoveryPickupRefs refs)
            {
                byte[] bytes = EncodeRecoveryInventory(this.inventory, refs);
                ValidateNpcContributionInventory(npcContributions, identity, this.inventory);
                ValidateCrestRecovery(crest, this.inventory, identity, 0, 0);
                return bytes;
            }

            byte[] EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.EncodeVitals(RecoveryPickupRefs refs, out string equipment)
            {
                byte[] vitals = new byte[VitalsRecordSize];
                equipment = refs.WriteText(this.vitals.equipText);
                WriteVitalsRecord(vitals, 0, slot, this.vitals, equipment);
                RequireRecovery(ReadRecoveryVitals(vitals, 0, refs) != null, "Invalid checkpoint life counters.");
                return vitals;
            }

            void EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.WriteNativeTail(System.IO.BinaryWriter writer, RecoveryPickupRefs refs)
            {
                WriteGunSoulRecovery(writer, gunSoul, refs);
            }

            void EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.WriteRecoveryTail(System.IO.BinaryWriter writer, RecoveryPickupRefs refs)
            {
                WriteNpcContributions(writer, npcContributions, refs);
                WriteNpcTradeJournal(writer, npcTransactions, refs);
                WriteNpcShopPersonal(writer, shop);
                WriteCrestRecovery(writer, crest);
            }

            void EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.ReadNativeTail(System.IO.BinaryReader reader, RecoveryPickupRefs refs)
            {
                this.inventory = DecodeRecoveryInventory(ReadCheckpointBytes(reader, reader.ReadInt32()), refs);
                RequireRecovery(this.inventory != null, "Invalid checkpoint player inventory.");
                byte[] vitals = ReadCheckpointBytes(reader, VitalsRecordSize);
                RequireRecovery(vitals[0] == slot, "Checkpoint life record has the wrong owner.");
                this.vitals = ReadRecoveryVitals(vitals, 0, refs);
                RequireRecovery(this.vitals != null, "Invalid checkpoint life counters.");
                gunSoul = ReadGunSoulRecovery(reader, refs);
            }

            void EtgMultiplayer.HostCheckpointCodecAndState.IPlayer.ReadRecoveryTail(System.IO.BinaryReader reader, RecoveryPickupRefs refs)
            {
                npcContributions.AddRange(ReadNpcContributions(reader, refs));
                npcTransactions = ReadNpcTradeJournal(reader, refs);
                if (reader.BaseStream.Position < reader.BaseStream.Length) shop = ReadNpcShopPersonal(reader);
                crest = ReadCrestRecovery(reader);
                this.vitals.equipText = ReadRecoveryEquipmentText(reader, this.inventory, refs);
            }
        }

        internal sealed class CheckpointNativeContext
        {
            public int mode, shortcut;
            public bool turbo, rainbow, teamMastery;
            public string injectedFlow = "";
            public RunData run;
            public MidGameStaticShopData shop;
            public GameStats generationStats;
            public readonly System.Collections.Generic.HashSet<GungeonFlags> flags = new System.Collections.Generic.HashSet<GungeonFlags>();
            // P5-9：神龛的跨层/跨局持久块（`ShrineMeta`，字段集与生命周期见该文件头）。
            // 它随 checkpoint 的不透明 blob 走 —— `IsCompleteCheckpointPacket` 只判表头与分块，
            // 所以这里加字段需要涨独立的 `HostCheckpointFormat`，不改 income 的 `RecoveryFormat`。
            // 原始 CheckpointPlayer 布局变化仍需同步公共兼容号。
            public ShrineMeta shrine;
        }

        private sealed class HostCheckpoint : EtgMultiplayer.HostCheckpointCodecAndState.IHost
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

            public HostCheckpoint() { }

            System.Guid EtgMultiplayer.HostCheckpointCodecAndState.IHost.id { get { return id; } set { id = value; } }
            System.Guid EtgMultiplayer.HostCheckpointCodecAndState.IHost.host { get { return host; } set { host = value; } }
            long EtgMultiplayer.HostCheckpointCodecAndState.IHost.created { get { return created; } set { created = value; } }
            uint EtgMultiplayer.HostCheckpointCodecAndState.IHost.epoch { get { return epoch; } set { epoch = value; } }
            uint EtgMultiplayer.HostCheckpointCodecAndState.IHost.layout { get { return layout; } set { layout = value; } }
            int EtgMultiplayer.HostCheckpointCodecAndState.IHost.hostSeed { get { return hostSeed; } set { hostSeed = value; } }
            bool EtgMultiplayer.HostCheckpointCodecAndState.IHost.ended { get { return ended; } set { ended = value; } }
            EtgMultiplayerPlugin.FloorDescriptor EtgMultiplayer.HostCheckpointCodecAndState.IHost.floor { get { return floor; } set { floor = value; } }
            EtgMultiplayerPlugin.CheckpointNativeContext EtgMultiplayer.HostCheckpointCodecAndState.IHost.native { get { return native; } set { native = value; } }
            System.Guid EtgMultiplayer.HostCheckpointCodecAndState.IHost.incomeBranch { get { return incomeBranch; } set { incomeBranch = value; } }
            ulong EtgMultiplayer.HostCheckpointCodecAndState.IHost.incomeCommit { get { return incomeCommit; } set { incomeCommit = value; } }
            long EtgMultiplayer.HostCheckpointCodecAndState.IHost.incomeCumulative { get { return incomeCumulative; } set { incomeCumulative = value; } }
            SharedKeyCheckpoint EtgMultiplayer.HostCheckpointCodecAndState.IHost.sharedKeys { get { return sharedKeys; } set { sharedKeys = value; } }
            byte EtgMultiplayer.HostCheckpointCodecAndState.IHost.lobbyRules { get { return lobbyRules; } set { lobbyRules = value; } }
            RunDifficultyRules EtgMultiplayer.HostCheckpointCodecAndState.IHost.DifficultyRules { get { return DifficultyRules; } set { DifficultyRules = value; } }
            bool EtgMultiplayer.HostCheckpointCodecAndState.IHost.DifficultyMigratedFromLegacy { get { return DifficultyMigratedFromLegacy; } set { DifficultyMigratedFromLegacy = value; } }
            int EtgMultiplayer.HostCheckpointCodecAndState.IHost.PlayerCount { get { return players.Count; } }
            bool EtgMultiplayer.HostCheckpointCodecAndState.IHost.HasExpectedOwner { get { return players.ContainsKey(0) && players[0].identity == host; } }
            void EtgMultiplayer.HostCheckpointCodecAndState.IHost.ValidateTradeJournal() { ValidateNpcTradeCheckpoint(this); }

            void EtgMultiplayer.HostCheckpointCodecAndState.IHost.WriteRosterEntry(int slot, System.IO.BinaryWriter writer, RecoveryPickupRefs refs, System.Collections.Generic.HashSet<System.Guid> identities, string[] cardText)
            {
                CheckpointPlayer player;
                if (!this.players.TryGetValue(slot, out player)) return;
                RequireRecovery(player.slot == slot && identities.Add(player.identity)
                    && this.stats.ContainsKey(slot) && this.stats[slot] != null
                    && this.lives.ContainsKey(slot) && this.lives[slot] != null,
                    "Inconsistent checkpoint roster.");
                ValidateNpcCheckpoint(player, this.epoch, this.floor.generation);
                if (player.crest != null)
                    foreach (CrestOfferingFrame frame in player.crest.transactions)
                        RequireRecovery(frame.epoch == this.epoch && frame.floor <= this.floor.generation,
                            "Crest transaction does not belong to the checkpoint world.");
                byte[] bytes = EncodeCheckpointPlayer(player, refs);
                writer.Write(bytes.Length); writer.Write(bytes);
                // 记录宽度跟着 `StatsRecordSize` 走：§11.89 把统计记录从 32 加到 36 之后，
                // 这里写死的 `new byte[32]` 会让 `WriteRunStatsRecord` 直接抛
                // "Destination array was not long enough"（实测 `r1-20260918-033504-517`：
                // lifecycle 场景每次冻结结算都抛，四端 `infra=INVALID`）。
                byte[] stats = new byte[StatsRecordSize];
                string projected = Instance.WriteRecoveryStatsRecord(stats, 0, slot, this.stats[slot], refs);
                if (cardText != null) cardText[slot] = projected;
                RequireRecovery(ReadRecoveryStatsRecord(stats, 0, refs) != null, "Invalid cooperative statistics.");
                writer.Write(stats);
                CoopLife life = this.lives[slot];
                RequireRecovery(life.identity == player.identity && life.deaths >= 0 && life.revivedDeaths >= 0
                    && life.revivedDeaths <= life.deaths && life.reviveFloor >= 0
                    && life.reviveFloor <= this.floor.generation, "Invalid cooperative life checkpoint.");
                writer.Write(life.deaths); writer.Write(life.revivedDeaths); writer.Write(life.reviveFloor);
                writer.Write(life.downed);
            }

            void EtgMultiplayer.HostCheckpointCodecAndState.IHost.ReadRosterEntry(System.IO.BinaryReader reader, RecoveryPickupRefs refs)
            {
                CheckpointPlayer player = DecodeCheckpointPlayer(ReadCheckpointBytes(reader, reader.ReadInt32()), refs);
                RequireRecovery(player != null && !this.players.ContainsKey(player.slot),
                    "Invalid or duplicate checkpoint player.");
                this.players.Add(player.slot, player);
                byte[] stats = ReadCheckpointBytes(reader, StatsRecordSize);
                RequireRecovery(stats[0] == player.slot, "Statistics belong to a different slot.");
                this.stats.Add(player.slot, ReadRecoveryStatsRecord(stats, 0, refs));
                this.lives.Add(player.slot, new CoopLife {
                    identity = player.identity, deaths = reader.ReadInt32(), revivedDeaths = reader.ReadInt32(),
                    reviveFloor = reader.ReadInt32(), downed = ReadCheckpointBool(reader)
                });
            }

            void EtgMultiplayer.HostCheckpointCodecAndState.IHost.WriteRosterTail(System.IO.BinaryWriter writer, RecoveryPickupRefs refs, string[] cardText)
            {
                WriteNpcTradeJournal(writer, this.npcTransactions, refs);
                writer.Write((byte)this.stats.Count);
                foreach (var entry in this.stats)
                {
                    writer.Write((byte)entry.Key);
                    writer.Write(cardText == null ? entry.Value.cardItemsText ?? "" : cardText[entry.Key]);
                }
            }

            void EtgMultiplayer.HostCheckpointCodecAndState.IHost.ReadRosterTail(System.IO.BinaryReader reader, RecoveryPickupRefs refs)
            {
                this.npcTransactions = ReadNpcTradeJournal(reader, refs);
                if (refs.Stamped || reader.BaseStream.Position < reader.BaseStream.Length)
                {
                    int equipmentCount = reader.ReadByte();
                    RequireRecovery(equipmentCount == this.stats.Count, "Invalid checkpoint equipment count.");
                    var slots = new HashSet<int>();
                    for (int index = 0; index < equipmentCount; index++)
                    {
                        int slot = reader.ReadByte();
                        RequireRecovery(this.stats.ContainsKey(slot) && slots.Add(slot),
                            "Invalid checkpoint equipment owner.");
                        ApplyCardItemsText(this.stats[slot], refs.ReadText(reader.ReadString()));
                    }
                }
                else
                    foreach (var entry in this.stats)
                        ApplyCardItemsText(entry.Value, this.players[entry.Key].vitals.equipText);
            }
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

        private static byte[] EncodeCheckpointPlayer(CheckpointPlayer player, RecoveryPickupRefs refs = null) { return EtgMultiplayer.HostCheckpointCodecAndState.EncodeCheckpointPlayer(player, refs); }
        private static CheckpointPlayer DecodeCheckpointPlayer(byte[] payload, RecoveryPickupRefs refs = null) { return EtgMultiplayer.HostCheckpointCodecAndState.DecodeCheckpointPlayer<CheckpointPlayer>(payload, refs); }
        private static byte[] EncodeHostCheckpoint(HostCheckpoint checkpoint, RecoveryPickupRefs refs = null) { return EtgMultiplayer.HostCheckpointCodecAndState.EncodeHostCheckpoint(checkpoint, refs); }
        private static HostCheckpoint DecodeHostCheckpointBody(byte[] payload, ushort version)
        {
            HostCheckpoint checkpoint = EtgMultiplayer.HostCheckpointCodecAndState.DecodeHostCheckpointBody<HostCheckpoint>(payload, version);
            // HCP 16–20 generated the saved layout using only the host's personal count.
            if (checkpoint != null && version < HostCheckpointFormatVersion)
                checkpoint.native.teamMastery = checkpoint.players[0].inventory.mastery > 0;
            return checkpoint;
        }
        private static void WriteCheckpointString(System.IO.BinaryWriter writer, string value, int maximum) { EtgMultiplayer.HostCheckpointCodecAndState.WriteCheckpointString(writer, value, maximum); }
        private static string ReadCheckpointString(System.IO.BinaryReader reader, int maximum) { return EtgMultiplayer.HostCheckpointCodecAndState.ReadCheckpointString(reader, maximum); }
        private static bool ReadCheckpointBool(System.IO.BinaryReader reader) { return EtgMultiplayer.HostCheckpointCodecAndState.ReadCheckpointBool(reader); }
        private static byte[] ReadCheckpointBytes(System.IO.BinaryReader reader, int length) { return EtgMultiplayer.HostCheckpointCodecAndState.ReadCheckpointBytes(reader, length); }
        private static uint CheckpointLayoutHash() { return EtgMultiplayer.HostCheckpointCodecAndState.CheckpointLayoutHash(); }
        private static HostCheckpoint DecodeHostCheckpoint(byte[] payload)
        {
            return DecodeHostCheckpointBody(payload, HostCheckpointFormatVersion);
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
                hitboxOffset = hitbox.UnitCenter - (UnityEngine.Vector2)player.transform.position, hitboxSize = hitbox.UnitDimensions
            };
            if (!newRun) localVitals.sequence = result.vitals.sequence;
            EtgMultiplayer.HostCheckpointCodecAndState.CaptureNativeStats(result);
            EncodeCheckpointPlayer(result);
            return result;
        }

        private static void RestoreCheckpointNativeStats(CheckpointPlayer player) { EtgMultiplayer.HostCheckpointCodecAndState.RestoreCheckpointNativeStats(player); }

        private static CheckpointNativeContext CaptureCheckpointNativeContext()
        {
            CheckpointNativeContext context = EtgMultiplayer.HostCheckpointCodecAndState.CaptureCheckpointNativeContext();
            context.shrine = Instance != null ? Instance.ShrineMetaForCheckpoint() : new ShrineMeta();
            return context;
        }

        internal void RegisterDifficultyScalingPatches(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(AIActor), "Awake", Type.EmptyTypes),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyLevelTranspiler"));
            h.Patch(AccessTools.Method(typeof(AIActor), "BecomeBlackPhantom", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyBeforeJam"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyLevelTranspiler"));
            // JammedUnbecomePostfix restores the normal modifiers before publishing the new max.
            h.Patch(AccessTools.Method(typeof(AIActor), "Start", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyActorStarted"));
            h.Patch(AccessTools.Method(typeof(AIActor), "OnDestroy", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyActorDestroyed"));
            h.Patch(AccessTools.Method(typeof(HealthHaver), "Start", Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyBossCapPostfix"));
            h.Patch(AccessTools.Method(typeof(BasicAttackBehavior), "Upkeep", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyLeafCooldownPrefix"));
            h.Patch(AccessTools.Method(typeof(ModifySpeedBehavior), "Update", Type.EmptyTypes),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyDynamicSpeedTranspiler"));
            h.Patch(AccessTools.Method(typeof(KeybulletFleeBehavior), "Flee", Type.EmptyTypes),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyDynamicSpeedTranspiler"));
        }

        // Replace just the two reads, not the getter also used by breakables and mirror images.
        private static IEnumerable<CodeInstruction> DifficultyLevelTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo getter = AccessTools.PropertyGetter(typeof(AIActor), "BaseLevelHealthModifier");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "DifficultyLevelHealthModifier");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call && getter.Equals(instruction.operand))
                {
                    instruction.opcode = OpCodes.Ldarg_0;
                    instruction.operand = null;
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Call, replacement);
                }
                else yield return instruction;
            }
        }

        private static float DifficultyLevelHealthModifier(AIActor actor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || actor.CompanionOwner != null || !actor.IsNormalEnemy)
                return AIActor.BaseLevelHealthModifier;
            GameLevelDefinition level = GameManager.Instance.GetLastLoadedLevelDefinition();
            RunDifficultyRules rules = plugin.GetActiveFloorDifficultyRules();
            float players = RunDifficultyRules.GetPlayerHealthScale(plugin.GetActiveFloorPlayerCount(),
                rules.HasFlag(RunDifficultyRules.FlagScaleByPlayers));
            return (level == null ? 1f : level.enemyHealthMultiplier) * players;
        }

        private static void DifficultyBossCapPostfix(HealthHaver __instance, ref float ___m_bossDpsCap)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !__instance.IsBoss || __instance.IsSubboss
                || ___m_bossDpsCap <= 0f) return;
            GameLevelDefinition level = GameManager.Instance.GetLastLoadedLevelDefinition();
            if (level != null)
                ___m_bossDpsCap = DifficultyScalingPolicy.ComputeScaledBossDpsCap(level.bossDpsCap,
                    ___m_bossDpsCap, plugin.GetActiveFloorPlayerCount(), plugin.GetActiveFloorDifficultyRules());
        }

        // Native jam caps lose information. Keep the pre-jam maximum even for a spawn-time roll
        // (Become runs inside Start), not just the factor to divide out on a later conversion.
        private sealed class DifficultyActorState
        {
            internal bool started, jammed;
            internal float beforeJam, baseMove;
            internal float cooldownBeforeJam = 1f;
            internal float hp = 1f, move = 1f, rate = 1f;
        }

        private readonly Dictionary<AIActor, DifficultyActorState> difficultyActors =
            new Dictionary<AIActor, DifficultyActorState>();

        private static DifficultyActorState DifficultyStateFor(AIActor actor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || actor.CompanionOwner != null
                || !actor.IsNormalEnemy || actor.healthHaver == null || actor.healthHaver.IsSubboss) return null;
            DifficultyActorState state;
            if (!plugin.difficultyActors.TryGetValue(actor, out state))
            {
                state = new DifficultyActorState();
                plugin.difficultyActors.Add(actor, state);
            }
            return state;
        }

        private static void DifficultyActorStarted(AIActor __instance)
        {
            DifficultyActorState state = DifficultyStateFor(__instance);
            if (state == null || state.started) return;
            state.started = true;
            state.jammed = __instance.IsBlackPhantom;
            if (!state.jammed) Instance.ApplyNormalDifficulty(__instance, state);
        }

        private void ApplyNormalDifficulty(AIActor actor, DifficultyActorState state)
        {
            HealthHaver health = actor.healthHaver;
            RunDifficultyRules rules = GetActiveFloorDifficultyRules();
            // Awake has already applied the floor and player coefficients. In this build the
            // UsesSimpleHealth exception is named healthIsNumberOfHits.
            bool boss = IsDifficultyBossActor(actor);
            float maximum = health.GetMaxHealth();
            // DisplaceBehavior.SpawnImage copies the already scaled host maximum.
            float target = actor.GetComponent<DisplacedImageController>() != null ? maximum
                : DifficultyScalingPolicy.ComputeScaledHealthMaximum(maximum, 1f, 1f,
                    boss, false, health.healthIsNumberOfHits, rules);
            state.hp = maximum > 0f ? target / maximum : 1f;
            if (target != maximum) health.SetHealthMaximum(target, null, true);
            state.move = DifficultyScalingPolicy.ComputeMobMoveSpeedScale(boss, false, rules);
            state.rate = DifficultyScalingPolicy.ComputeMobAttackRateScale(boss, false, rules);
            state.baseMove = actor.MovementSpeed;
            actor.MovementSpeed = state.baseMove * state.move;
        }

        // Both behaviors can skip the write. Scale the native turbo-adjusted speed only
        // when assigned, before Flee starts pathfinding with the new speed.
        private static IEnumerable<CodeInstruction> DifficultyDynamicSpeedTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo speed = AccessTools.Field(typeof(AIActor), "MovementSpeed");
            MethodInfo setter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "DifficultySetDynamicSpeed");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Stfld && speed.Equals(instruction.operand))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = setter;
                }
                yield return instruction;
            }
        }

        private static void DifficultySetDynamicSpeed(AIActor actor, float speed)
        {
            EtgMultiplayerPlugin plugin = Instance;
            DifficultyActorState state;
            if (plugin != null && plugin.sessionStarted && plugin.hosting && !actor.IsBlackPhantom
                && plugin.difficultyActors.TryGetValue(actor, out state) && state.started && !state.jammed)
            {
                state.baseMove = speed;
                speed = speed * state.move * plugin.GetActiveEliteMoveSpeedMultiplier(actor);
            }
            actor.MovementSpeed = speed;
        }

        private static void DifficultyBeforeJam(AIActor __instance)
        {
            if (__instance.IsBlackPhantom) return;
            DifficultyActorState state = DifficultyStateFor(__instance);
            if (state == null || state.jammed) return;
            state.jammed = true;
            Instance.ReleaseDifficultyBoss(__instance);
            HealthHaver health = __instance.healthHaver;
            state.beforeJam = health.GetMaxHealth() / state.hp;
            if (state.hp != 1f) health.SetHealthMaximum(state.beforeJam, null, true);
            // The Swift factor was removed first. Preserve unrelated native speed changes.
            __instance.MovementSpeed = Mathf.Approximately(__instance.MovementSpeed, state.baseMove * state.move)
                ? state.baseMove : __instance.MovementSpeed / state.move;
            if (__instance.behaviorSpeculator != null)
                state.cooldownBeforeJam = __instance.behaviorSpeculator.CooldownScale;
            state.hp = state.move = state.rate = 1f;
            Instance.ApplyJammedRulesToActor(__instance);
        }

        private void RestoreDifficultyAfterJam(AIActor actor)
        {
            DifficultyActorState state;
            if (actor.IsBlackPhantom || !difficultyActors.TryGetValue(actor, out state) || !state.jammed) return;
            state.jammed = false;
            RestoreOverwrittenJamCooldown(actor, state.cooldownBeforeJam);
            if (state.beforeJam > 0f) actor.healthHaver.SetHealthMaximum(state.beforeJam, null, true);
            if (state.started) ApplyNormalDifficulty(actor, state);
        }

        // DecrementTimer subtracts delta * CooldownScale next. Add only the rate difference
        // to the leaf, never touching freeze/turbo, damage-reset timers or shared cooldowns.
        private static void DifficultyLeafCooldownPrefix(BasicAttackBehavior __instance, AIActor ___m_aiActor,
            float ___m_deltaTime, ref float ___m_cooldownTimer)
        {
            // TimedAttackBehavior calls both base.Upkeep() and its child's Upkeep().
            if (__instance is TimedAttackBehavior || ___m_cooldownTimer <= 0f || ___m_aiActor == null
                || ___m_aiActor.IsBlackPhantom || Instance == null) return;
            DifficultyActorState state;
            if (Instance.difficultyActors.TryGetValue(___m_aiActor, out state) && state.rate != 1f)
                ___m_cooldownTimer -= ___m_deltaTime * ___m_aiActor.behaviorSpeculator.CooldownScale * (state.rate - 1f);
        }

        private static void DifficultyActorDestroyed(AIActor __instance)
        {
            if (Instance == null) return;
            Instance.ReleaseDifficultyBoss(__instance);
            Instance.difficultyActors.Remove(__instance);
        }

        private bool EligibleForDifficultyBossJam(AIActor actor, RunDifficultyRules rules)
        {
            // Spawned copies can retain a host GUID. Keep their native Prevent/host rules intact.
            return DifficultyScalingPolicy.AllowsBossJamExtras(rules)
                && actor.GetComponent<MirrorImageController>() == null
                && actor.GetComponent<DisplacedImageController>() == null
                && actor.GetComponent<BashelliskBodyPickupController>() == null
                && DifficultyBossRegistry.IsBossExtraJamAllowed(DifficultyBossEncounter(actor));
        }
    }
}
#endif
