using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject
    {
        public PickupObject pickup;
        public EncounterTrackable trackable;
        public static int componentReads;
        public T GetComponent<T>() where T : class
        {
            componentReads++;
            return typeof(T) == typeof(PickupObject) ? pickup as T : trackable as T;
        }
    }
    public static class Mathf
    {
        public static int Clamp(int value, int minimum, int maximum)
        { return Math.Max(minimum, Math.Min(maximum, value)); }
    }
}

public class PickupObject
{
    public enum ItemQuality { EXCLUDED = -100, SPECIAL = -50, COMMON = 0, D, C, B, A, S }
    public int PickupObjectId;
    public ItemQuality quality;
    public readonly GameObject gameObject;
    public PickupObject() { gameObject = new GameObject { pickup = this }; }
    public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
}
public class Gun : PickupObject { }
public class PassiveItem : PickupObject { }
public class PlayerItem : PickupObject { }
public class SpiceItem : PlayerItem { }
public class HealthPickup : PickupObject { }
public class AmmoPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { }
public class CurrencyPickup : PickupObject { }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
public static class GlobalItemIds { public const int Spice = 276; }
public class EncounterTrackable
{
    public bool unlocked = true;
    public static int checks;
    public bool PrerequisitesMet() { checks++; return unlocked; }
}
public class DungeonPrerequisite
{
    public bool fulfilled = true;
    public static int checks;
    public bool CheckConditionsFulfilled() { checks++; return fulfilled; }
}
public class WeightedGameObject
{
    public GameObject gameObject;
    public float weight = 1f;
    public DungeonPrerequisite[] additionalPrerequisites;
}
public class GenericLootTable
{
    public readonly List<WeightedGameObject> items = new List<WeightedGameObject>();
    public int compileCalls;
    public List<WeightedGameObject> GetCompiledRawItems() { compileCalls++; return items; }
}
public class RewardManager
{
    public readonly GenericLootTable GunsLootTable = new GenericLootTable(), ItemsLootTable = new GenericLootTable();
}
public class Dungeon { public int BossMasteryTokenItemId = 900; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly RewardManager RewardManager = new RewardManager();
    public readonly Dungeon Dungeon = new Dungeon();
}
public class PickupCatalog : List<PickupObject>
{
    public int traversals;
    public new List<PickupObject>.Enumerator GetEnumerator() { traversals++; return base.GetEnumerator(); }
}
public class PickupObjectDatabase
{
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly PickupCatalog Objects = new PickupCatalog();
    public readonly Dictionary<int, PickupObject> byId = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id)
    {
        PickupObject pickup;
        return Instance.byId.TryGetValue(id, out pickup) ? pickup : null;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private uint sessionEpoch = 123;
        private static PickupState CapturePickupState(PickupObject pickup)
        { return new PickupState { pickupId = pickup.PickupObjectId, kind = EquipmentKind(pickup) }; }
        private void LogBoth(string message) { throw new InvalidOperationException(message); }

        private sealed class AssertionFailure : Exception
        {
            public readonly string code;
            public AssertionFailure(string value, string detail) : base(detail) { code = value; }
        }
        private static void Require(bool condition, string code, string detail)
        { if (!condition) throw new AssertionFailure(code, detail); }
        private static EtgMultiplayerPlugin Fresh()
        {
            GameManager.Instance = new GameManager();
            PickupObjectDatabase.Instance = new PickupObjectDatabase();
            GameObject.componentReads = EncounterTrackable.checks = DungeonPrerequisite.checks = 0;
            return new EtgMultiplayerPlugin();
        }
        private static GenericLootTable Table(byte kind)
        {
            return kind == 1 ? GameManager.Instance.RewardManager.GunsLootTable
                : GameManager.Instance.RewardManager.ItemsLootTable;
        }
        private static PickupObject Register(int id, byte kind, PickupObject.ItemQuality quality)
        {
            PickupObject pickup = kind == 1 ? (PickupObject)new Gun()
                : kind == 2 ? (PickupObject)new PassiveItem() : kind == 3 ? (PickupObject)new PlayerItem()
                : new HealthPickup();
            pickup.PickupObjectId = id;
            pickup.quality = quality;
            PickupObjectDatabase.Instance.Objects.Add(pickup);
            PickupObjectDatabase.Instance.byId[id] = pickup;
            return pickup;
        }
        private static WeightedGameObject Offer(PickupObject pickup, GenericLootTable table)
        {
            WeightedGameObject entry = new WeightedGameObject { gameObject = pickup.gameObject };
            table.items.Add(entry);
            return entry;
        }
        private static PickupState Populate(byte kind, int perTier)
        {
            for (int quality = 0; quality <= 5; quality++)
                for (int ordinal = 0; ordinal < perTier; ordinal++)
                    Offer(Register(1000 + quality * 10 + ordinal, kind, (PickupObject.ItemQuality)quality), Table(kind));
            return CapturePickupState(PickupObjectDatabase.GetById(1030));
        }
        private static int Traversals()
        {
            return PickupObjectDatabase.Instance.Objects.traversals
                + Table(1).compileCalls + Table(2).compileCalls;
        }
        private static HashSet<int> Draw(EtgMultiplayerPlugin plugin, PickupState source, int count, string tokenPrefix)
        {
            HashSet<int> seen = new HashSet<int>();
            for (int index = 0; index < count; index++)
                seen.Add(plugin.RollPersonalRewardState(source, 1, tokenPrefix + index).pickupId);
            return seen;
        }
        private static void DatabaseOnly(int forbiddenId, PickupObject.ItemQuality sourceQuality)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            Populate(2, 1);
            PickupState source = CapturePickupState(PickupObjectDatabase.GetById(1000 + (int)sourceQuality * 10));
            Register(forbiddenId, 2, forbiddenId == 303 ? PickupObject.ItemQuality.S : PickupObject.ItemQuality.B);
            HashSet<int> seen = Draw(plugin, source, 2048, "database-only-" + sourceQuality + "-");
            Require(!seen.Contains(forbiddenId), "DATABASE_ONLY_SELECTED", "database-only id=" + forbiddenId + " source=" + sourceQuality);
            int[] expected = new int[] { 1000 + (int)sourceQuality * 10 };
            Require(seen.SetEquals(expected), "NORMAL_POOL_LOST", "ordinary pool for source=" + sourceQuality);
        }
        private static void TableRouting(byte kind)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PickupState source = Populate(kind, 1);
            GenericLootTable wrongTable = kind == 1 ? Table(2) : Table(1);
            for (int quality = 2; quality <= 4; quality++)
                Offer(Register(2000 + quality, kind, (PickupObject.ItemQuality)quality), wrongTable);
            HashSet<int> seen = Draw(plugin, source, 1024, "routing-");
            Require(seen.SetEquals(new int[] { 1030 }) && wrongTable.compileCalls == 0
                && Table(kind).compileCalls == 1024 && PickupObjectDatabase.Instance.Objects.traversals == 0,
                "WRONG_REWARD_TABLE", "kind=" + kind + " must use only its compiled reward table");
        }
        private static void Distribution(byte kind, PickupObject.ItemQuality sourceQuality)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            Populate(kind, 1);
            PickupState source = CapturePickupState(PickupObjectDatabase.GetById(1000 + (int)sourceQuality * 10));
            for (byte otherKind = 1; otherKind <= 3; otherKind++)
                if (otherKind != kind)
                    for (int quality = 0; quality <= 5; quality++)
                        Offer(Register(3000 + otherKind * 100 + quality, otherKind, (PickupObject.ItemQuality)quality), Table(kind));
            int lower = 0, same = 0, upper = 0;
            const int samples = 12000;
            for (int index = 0; index < samples; index++)
            {
                PickupState result = plugin.RollPersonalRewardState(source, 1, "distribution-" + index);
                PickupObject pickup = PickupObjectDatabase.GetById(result.pickupId);
                Require(EquipmentKind(pickup) == kind && result.kind == kind, "WRONG_KIND", "kind=" + kind);
                int delta = (int)pickup.quality - (int)sourceQuality;
                if (delta < 0) lower++; else if (delta > 0) upper++; else same++;
            }
            Console.WriteLine("OBSERVED quality kind=" + kind + " source=" + sourceQuality
                + " samples=" + samples + " lower=" + lower + " same=" + same + " upper=" + upper);
            Require(lower == 0 && upper == 0 && same == samples,
                "QUALITY_PROBABILITY", "strict 100% same-tier personal reward draw");
        }
        private static void ExactCopy(string mode)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PickupState source = Populate(3, 1);
            int slot = 1;
            if (mode == "slot0") slot = 0;
            else if (mode == "kind4") source = CapturePickupState(Register(85, 4, PickupObject.ItemQuality.B));
            else if (mode == "master-round") source = CapturePickupState(Register(900, 2, PickupObject.ItemQuality.B));
            else if (mode == "spice") source.pickupId = GlobalItemIds.Spice;
            else if (mode == "rat-elimentaler") source = CapturePickupState(Register(626, 1, PickupObject.ItemQuality.S));
            else if (mode == "rat-cheese") source = CapturePickupState(Register(662, 3, PickupObject.ItemQuality.A));
            else if (mode == "rat-sack") source = CapturePickupState(Register(663, 3, PickupObject.ItemQuality.A));
            else if (mode == "rat-boots") source = CapturePickupState(Register(667, 2, PickupObject.ItemQuality.A));
            source.uses = 7;
            source.extra.Add("original-state");
            for (int replay = 0; replay < 8; replay++)
                Require(ReferenceEquals(source, plugin.RollPersonalRewardState(source, slot, mode)),
                    "EXACT_COPY_CHANGED", mode);
            Require(plugin.personalRewardRolls.Count == 0 && Traversals() == 0 && GameObject.componentReads == 0,
                "EXACT_COPY_TRAVERSED", mode + " consumed a pool/cache");
        }
        private static void SpiceCandidate()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PickupState source = Populate(3, 1);
            SpiceItem spice = new SpiceItem { PickupObjectId = GlobalItemIds.Spice, quality = PickupObject.ItemQuality.B };
            PickupObjectDatabase.Instance.Objects.Add(spice);
            PickupObjectDatabase.Instance.byId[spice.PickupObjectId] = spice;
            Offer(spice, Table(3));
            Require(!Draw(plugin, source, 2048, "spice-candidate-").Contains(GlobalItemIds.Spice),
                "SPICE_REROLLED", "ordinary active reward selected SpiceItem");
        }
        private static void SpecialSource(byte kind, PickupObject.ItemQuality quality)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            Populate(kind, 1);
            PickupState source = CapturePickupState(Register(243, kind, quality));
            source.flags = 6;
            source.ammo = 17;
            source.clip = 3;
            source.uses = 7;
            source.extra.Add("quest-state");
            for (int tokenIndex = 0; tokenIndex < 128; tokenIndex++)
            {
                string token = "special-source-" + tokenIndex;
                for (int slot = 0; slot <= 3; slot++)
                    for (int replay = 0; replay < 2; replay++)
                        Require(ReferenceEquals(source, plugin.RollPersonalRewardState(source, slot, token)),
                            "SPECIAL_SOURCE_REPLACED", "kind=" + kind + " quality=" + quality + " slot=" + slot);
            }
            Require(Traversals() == 0 && GameObject.componentReads == 0 && source.flags == 6
                && source.ammo == 17 && source.clip == 3 && source.uses == 7 && (string)source.extra[0] == "quest-state",
                "SPECIAL_SOURCE_STATE_CHANGED", "no ordinary table reads or native state changes");
        }
        private static void EncounterPrerequisites()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PickupState source = Populate(2, 1);
            for (int quality = 2; quality <= 4; quality++)
            {
                PickupObject locked = Register(4000 + quality, 2, (PickupObject.ItemQuality)quality);
                locked.gameObject.trackable = new EncounterTrackable { unlocked = false };
                Offer(locked, Table(2));
                PickupObject unlocked = PickupObjectDatabase.GetById(1000 + quality * 10);
                unlocked.gameObject.trackable = new EncounterTrackable();
            }
            Require(Draw(plugin, source, 1024, "encounter-").SetEquals(new int[] { 1030 })
                && EncounterTrackable.checks > 0, "ENCOUNTER_PREREQUISITE", "locked candidate selected or unlocked candidate lost");
        }
        private static void EntryWeight(float weight)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PickupState source = Populate(2, 1);
            for (int quality = 2; quality <= 4; quality++)
                Offer(Register(4000 + quality, 2, (PickupObject.ItemQuality)quality), Table(2)).weight = weight;
            Require(Draw(plugin, source, 1024, "entry-weight-").SetEquals(new int[] { 1030 }),
                "NONPOSITIVE_WEIGHT_SELECTED", "weight=" + weight);
        }
        private static void AdditionalPrerequisites()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PickupState source = Populate(2, 1);
            for (int quality = 2; quality <= 4; quality++)
                for (int failedIndex = 0; failedIndex < 2; failedIndex++)
                {
                    WeightedGameObject entry = Offer(Register(4000 + quality * 10 + failedIndex, 2,
                        (PickupObject.ItemQuality)quality), Table(2));
                    entry.additionalPrerequisites = new DungeonPrerequisite[] {
                        new DungeonPrerequisite { fulfilled = failedIndex != 0 },
                        new DungeonPrerequisite { fulfilled = failedIndex != 1 } };
                }
            Require(Draw(plugin, source, 1024, "extra-prerequisites-").SetEquals(new int[] { 1030 }),
                "ADDITIONAL_PREREQUISITE_SELECTED", "failed first or second prerequisite was ignored");
            Require(DungeonPrerequisite.checks > 0, "ADDITIONAL_PREREQUISITE_UNCHECKED", "no condition evaluated");
        }
        private static void EligibleEntries()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PickupState source = Populate(2, 3);
            int idx = 0;
            foreach (WeightedGameObject entry in Table(2).items)
            {
                if (entry.gameObject.pickup.quality != PickupObject.ItemQuality.B) continue;
                entry.weight = idx == 0 ? 0.001f : idx == 1 ? 1f : 1000f;
                if (idx == 1) entry.additionalPrerequisites = new DungeonPrerequisite[0];
                if (idx == 2) entry.additionalPrerequisites = new DungeonPrerequisite[] {
                    new DungeonPrerequisite(), new DungeonPrerequisite() };
                idx++;
            }
            Require(Draw(plugin, source, 4096, "eligible-").SetEquals(new int[] { 1030, 1031, 1032 }),
                "ELIGIBLE_ENTRY_LOST", "positive weights and null/empty/all-true prerequisites remain eligible");
        }
        private static void CandidateFilters()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PickupState source = Populate(1, 1);
            Offer(Register(4001, 1, PickupObject.ItemQuality.SPECIAL), Table(1));
            Offer(Register(4002, 1, PickupObject.ItemQuality.EXCLUDED), Table(1));
            Offer(Register(-1, 1, PickupObject.ItemQuality.B), Table(1));
            Offer(Register(65536, 1, PickupObject.ItemQuality.B), Table(1));
            Require(Draw(plugin, source, 1024, "candidate-filters-").SetEquals(new int[] { 1030 }),
                "INVALID_CANDIDATE", "candidate quality/id filters changed");
        }
        private static void DedupAndExhaustion()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PickupState source = Populate(2, 3);
            for (int token = 0; token < 128; token++)
            {
                HashSet<int> seen = new HashSet<int>();
                for (int slot = 1; slot <= 3; slot++)
                    Require(seen.Add(plugin.RollPersonalRewardState(source, slot, "dedup-" + token).pickupId),
                        "FRESH_POOL_IGNORED", "duplicate despite three alternatives per tier");
            }
            plugin = Fresh();
            source = Populate(2, 1);
            Dictionary<int, int> exhausted = new Dictionary<int, int> { { 1, 1020 }, { 2, 1030 }, { 3, 1040 } };
            for (int token = 0; token < 128; token++)
                Require(exhausted.ContainsValue(plugin.RollRewardPickupId(source, 1, "exhausted-" + token, exhausted)),
                    "EXHAUSTED_POOL_LOST", "exhausted tier must allow a repeat");
        }
        private static void CachedReplay()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            PickupState source = Populate(2, 3);
            foreach (WeightedGameObject entry in Table(2).items)
            {
                entry.gameObject.trackable = new EncounterTrackable();
                entry.additionalPrerequisites = new DungeonPrerequisite[] { new DungeonPrerequisite() };
            }
            Dictionary<int, int> first = new Dictionary<int, int>();
            for (int slot = 1; slot <= 3; slot++)
            {
                first[slot] = plugin.RollPersonalRewardState(source, slot, "cache").pickupId;
                Require(Traversals() == slot, "FIRST_ROLL_TRAVERSAL", "one traversal for each new token/slot");
            }
            int reads = GameObject.componentReads, encounter = EncounterTrackable.checks, prerequisites = DungeonPrerequisite.checks;
            Table(1).items.Clear();
            Table(2).items.Clear();
            PickupObjectDatabase.Instance.Objects.Clear();
            for (int replay = 0; replay < 16; replay++)
                for (int slot = 1; slot <= 3; slot++)
                    Require(plugin.RollPersonalRewardState(source, slot, "cache").pickupId == first[slot],
                        "CACHED_ID_CHANGED", "replay after live pool was cleared");
            Require(Traversals() == 3 && GameObject.componentReads == reads && EncounterTrackable.checks == encounter
                && DungeonPrerequisite.checks == prerequisites && plugin.personalRewardRolls.Count == 1
                && plugin.personalRewardRolls["cache"].Count == 3, "REPLAY_RETRAVERSED", "cached token/slot touched eligibility again");
            Require(ReferenceEquals(source, plugin.RollPersonalRewardState(source, 1, "new-token")) && Traversals() == 4,
                "NEW_TOKEN_CACHE_SCOPE", "new token must observe empty pool and preserve source");
            plugin.RollPersonalRewardState(source, 1, "new-token");
            Require(Traversals() == 4, "EMPTY_POOL_RETRAVERSED", "fallback result must also be cached");
        }
        public static int RunEligibilityTests()
        {
            KeyValuePair<string, Action>[] cases = new KeyValuePair<string, Action>[] {
                new KeyValuePair<string, Action>("database-only-303-from-A", delegate { DatabaseOnly(303, PickupObject.ItemQuality.A); }),
                new KeyValuePair<string, Action>("database-only-303-from-S", delegate { DatabaseOnly(303, PickupObject.ItemQuality.S); }),
                new KeyValuePair<string, Action>("database-only-305", delegate { DatabaseOnly(305, PickupObject.ItemQuality.B); }),
                new KeyValuePair<string, Action>("gun-table", delegate { TableRouting(1); }),
                new KeyValuePair<string, Action>("passive-table", delegate { TableRouting(2); }),
                new KeyValuePair<string, Action>("active-table", delegate { TableRouting(3); }),
                new KeyValuePair<string, Action>("gun-quality", delegate { Distribution(1, PickupObject.ItemQuality.B); }),
                new KeyValuePair<string, Action>("passive-quality", delegate { Distribution(2, PickupObject.ItemQuality.B); }),
                new KeyValuePair<string, Action>("active-quality", delegate { Distribution(3, PickupObject.ItemQuality.B); }),
                new KeyValuePair<string, Action>("common-boundary", delegate { Distribution(1, PickupObject.ItemQuality.COMMON); }),
                new KeyValuePair<string, Action>("d-boundary", delegate { Distribution(1, PickupObject.ItemQuality.D); }),
                new KeyValuePair<string, Action>("s-boundary", delegate { Distribution(1, PickupObject.ItemQuality.S); }),
                new KeyValuePair<string, Action>("slot0", delegate { ExactCopy("slot0"); }),
                new KeyValuePair<string, Action>("kind4", delegate { ExactCopy("kind4"); }),
                new KeyValuePair<string, Action>("master-round", delegate { ExactCopy("master-round"); }),
                new KeyValuePair<string, Action>("spice-copy", delegate { ExactCopy("spice"); }),
                new KeyValuePair<string, Action>("rat-elimentaler", delegate { ExactCopy("rat-elimentaler"); }),
                new KeyValuePair<string, Action>("rat-cheese", delegate { ExactCopy("rat-cheese"); }),
                new KeyValuePair<string, Action>("rat-sack", delegate { ExactCopy("rat-sack"); }),
                new KeyValuePair<string, Action>("rat-boots", delegate { ExactCopy("rat-boots"); }),
                new KeyValuePair<string, Action>("spice-candidate", SpiceCandidate),
                new KeyValuePair<string, Action>("special-gun", delegate { SpecialSource(1, PickupObject.ItemQuality.SPECIAL); }),
                new KeyValuePair<string, Action>("special-passive", delegate { SpecialSource(2, PickupObject.ItemQuality.SPECIAL); }),
                new KeyValuePair<string, Action>("special-active", delegate { SpecialSource(3, PickupObject.ItemQuality.SPECIAL); }),
                new KeyValuePair<string, Action>("excluded-gun", delegate { SpecialSource(1, PickupObject.ItemQuality.EXCLUDED); }),
                new KeyValuePair<string, Action>("excluded-passive", delegate { SpecialSource(2, PickupObject.ItemQuality.EXCLUDED); }),
                new KeyValuePair<string, Action>("excluded-active", delegate { SpecialSource(3, PickupObject.ItemQuality.EXCLUDED); }),
                new KeyValuePair<string, Action>("encounter-prerequisites", EncounterPrerequisites),
                new KeyValuePair<string, Action>("zero-weight", delegate { EntryWeight(0); }),
                new KeyValuePair<string, Action>("negative-weight", delegate { EntryWeight(-1); }),
                new KeyValuePair<string, Action>("additional-prerequisites", AdditionalPrerequisites),
                new KeyValuePair<string, Action>("eligible-entries", EligibleEntries),
                new KeyValuePair<string, Action>("candidate-filters", CandidateFilters),
                new KeyValuePair<string, Action>("dedup-exhaustion", DedupAndExhaustion),
                new KeyValuePair<string, Action>("cached-replay", CachedReplay)
            };
            int failures = 0, errors = 0;
            foreach (KeyValuePair<string, Action> test in cases)
            {
                try { test.Value(); Console.WriteLine("PASS " + test.Key); }
                catch (AssertionFailure failure)
                {
                    failures++;
                    Console.WriteLine("FAIL " + test.Key + " | " + failure.code + " | " + failure.Message);
                }
                catch (Exception error)
                {
                    errors++;
                    Console.WriteLine("ERROR " + test.Key + " | " + error.GetType().Name + " | " + error.Message);
                }
            }
            Console.WriteLine("SUMMARY cases=" + cases.Length + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
public static class RewardLootEligibilityTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunEligibilityTests(); }
}
