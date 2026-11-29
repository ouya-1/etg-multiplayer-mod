using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject
    {
        public PickupObject pickup;
        public EncounterTrackable trackable;
        public T GetComponent<T>() where T : class
        {
            return typeof(T) == typeof(PickupObject) ? pickup as T : trackable as T;
        }
    }
    public static class Mathf
    {
        public static int Clamp(int value, int minimum, int maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }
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
    public bool PrerequisitesMet() { return unlocked; }
}
public class DungeonPrerequisite
{
    public bool fulfilled = true;
    public bool CheckConditionsFulfilled() { return fulfilled; }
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
public class PickupObjectDatabase
{
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
    public static bool HasInstance { get { return Instance != null; } }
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
        private uint sessionEpoch = 321;
        private readonly Dictionary<int, string> equipTextBySlot = new Dictionary<int, string>();

        private static PickupState CapturePickupState(PickupObject pickup)
        {
            return new PickupState { pickupId = pickup.PickupObjectId, kind = EquipmentKind(pickup) };
        }

        private void LogBoth(string message) { throw new InvalidOperationException(message); }

        partial void CollectPersonalSlotOwnedIds(int slot, HashSet<int> owned)
        {
            string text;
            if (equipTextBySlot.TryGetValue(slot, out text))
                PersonalLootDedupRules.ParseEquipmentIds(text, owned);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static EtgMultiplayerPlugin Fresh()
        {
            GameManager.Instance = new GameManager();
            PickupObjectDatabase.Instance = new PickupObjectDatabase();
            return new EtgMultiplayerPlugin();
        }

        private static PickupObject Register(int id, byte kind, PickupObject.ItemQuality quality, GenericLootTable table)
        {
            PickupObject pickup = kind == 1 ? (PickupObject)new Gun()
                : kind == 2 ? (PickupObject)new PassiveItem() : (PickupObject)new PlayerItem();
            pickup.PickupObjectId = id;
            pickup.quality = quality;
            PickupObjectDatabase.Instance.byId[id] = pickup;
            if (table != null) table.items.Add(new WeightedGameObject { gameObject = pickup.gameObject, weight = 1f });
            return pickup;
        }

        public static int RunDedupTests()
        {
            // 1. ParseEquipmentIds
            HashSet<int> parsed = new HashSet<int>();
            PersonalLootDedupRules.ParseEquipmentIds(null, parsed);
            PersonalLootDedupRules.ParseEquipmentIds("", parsed);
            PersonalLootDedupRules.ParseEquipmentIds(" , -5, 0, abc, 65536, 12, 45 , 12, 300 ", parsed);
            Require(parsed.SetEquals(new int[] { 12, 45, 300 }), "ParseEquipmentIds mismatch");

            // 2. Owned gun/passive exclusion across all reachable tiers around B (C, B, A)
            EtgMultiplayerPlugin plugin = Fresh();
            GenericLootTable gunTable = GameManager.Instance.RewardManager.GunsLootTable;
            GenericLootTable itemTable = GameManager.Instance.RewardManager.ItemsLootTable;
            for (int q = (int)PickupObject.ItemQuality.C; q <= (int)PickupObject.ItemQuality.A; q++)
            {
                Register(2000 + q * 10 + 1, 1, (PickupObject.ItemQuality)q, gunTable);
                Register(2000 + q * 10 + 2, 1, (PickupObject.ItemQuality)q, gunTable);
                Register(3000 + q * 10 + 1, 2, (PickupObject.ItemQuality)q, itemTable);
                Register(3000 + q * 10 + 2, 2, (PickupObject.ItemQuality)q, itemTable);
            }
            plugin.equipTextBySlot[1] = "2021,2031,2041,3021,3031,3041";
            PickupState gunSource = new PickupState { pickupId = 2031, kind = 1 };
            PickupState itemSource = new PickupState { pickupId = 3031, kind = 2 };
            for (int i = 0; i < 64; i++)
            {
                int rolledGun = plugin.RollPersonalRewardState(gunSource, 1, "owned-gun-" + i).pickupId;
                int rolledItem = plugin.RollPersonalRewardState(itemSource, 1, "owned-item-" + i).pickupId;
                Require(rolledGun == 2032, "Expected strict same-tier unowned gun 2032 for slot 1, got: " + rolledGun);
                Require(rolledItem == 3032, "Expected strict same-tier unowned passive 3032 for slot 1, got: " + rolledItem);
            }
            Console.WriteLine("PASS owned-exclusion");

            // 3. Per-run seen history persists across floor transitions (personalRewardRolls.Clear)
            plugin = Fresh();
            gunTable = GameManager.Instance.RewardManager.GunsLootTable;
            Register(5001, 1, PickupObject.ItemQuality.B, gunTable);
            Register(5002, 1, PickupObject.ItemQuality.B, gunTable);
            PickupState sourceB = new PickupState { pickupId = 5001, kind = 1 };
            int firstPick = plugin.RollPersonalRewardState(sourceB, 1, "floor1-chest").pickupId;
            plugin.personalRewardRolls.Clear(); // Simulates ClearWorldLootState on floor transition
            int secondPick = plugin.RollPersonalRewardState(sourceB, 1, "floor2-chest").pickupId;
            Require((firstPick == 5001 && secondPick == 5002) || (firstPick == 5002 && secondPick == 5001),
                "Run seen history across floors failed: first=" + firstPick + " second=" + secondPick);

            // 4. Per-slot isolation (slot 1 seeing 5001+5002 does not block slot 2)
            HashSet<int> slot2Picks = new HashSet<int>();
            for (int i = 0; i < 16; i++)
                slot2Picks.Add(plugin.RollPersonalRewardState(sourceB, 2, "slot2-chest-" + i).pickupId);
            Require(slot2Picks.SetEquals(new int[] { 5001, 5002 }), "Slot 2 was polluted by slot 1 history");

            // 5. Run reset restores pool
            plugin.personalSlotSeenPickups.Clear();
            int afterReset = plugin.RollPersonalRewardState(sourceB, 1, "next-run-chest").pickupId;
            Require(afterReset == 5001 || afterReset == 5002, "Reset run history unexpected id=" + afterReset);
            Console.WriteLine("PASS run-history-across-floors-and-reset");

            // 6. Empty rolled tier falls back to baseQuality with only 1 GetCompiledRawItems() call
            plugin = Fresh();
            itemTable = GameManager.Instance.RewardManager.ItemsLootTable;
            // Source is quality D; COMMON tier has 0 items, C tier has 0 items, D tier has 6001 & 6002
            PickupObject srcD = Register(6001, 2, PickupObject.ItemQuality.D, itemTable);
            Register(6002, 2, PickupObject.ItemQuality.D, itemTable);
            plugin.equipTextBySlot[1] = "6001";
            PickupState stateD = CapturePickupState(srcD);
            for (int i = 0; i < 64; i++)
            {
                int callsBefore = itemTable.compileCalls;
                int picked = plugin.RollPersonalRewardState(stateD, 1, "fallback-d-" + i).pickupId;
                Require(itemTable.compileCalls - callsBefore == 1, "Must call GetCompiledRawItems once per roll");
                Require(picked == 6002, "Fallback from empty tier must exclude owned 6001 and pick 6002, got " + picked);
            }
            Console.WriteLine("PASS empty-tier-fallback-single-compile");

            // 7. Pool exhaustion fallback when all tier items are owned
            plugin = Fresh();
            itemTable = GameManager.Instance.RewardManager.ItemsLootTable;
            PickupObject onlyItem = Register(7001, 2, PickupObject.ItemQuality.B, itemTable);
            plugin.equipTextBySlot[1] = "7001";
            int exhaustedPick = plugin.RollPersonalRewardState(CapturePickupState(onlyItem), 1, "all-owned").pickupId;
            Require(exhaustedPick == 7001, "Exhausted fallback should still return valid id");
            Console.WriteLine("PASS pool-exhaustion-fallback");

            // 8. ShouldRecordEncounterDifferentiator rules
            Require(PersonalLootDedupRules.ShouldRecordEncounterDifferentiator(true, false, false, false, 0),
                "Normal equipment diff=0 should record");
            Require(!PersonalLootDedupRules.ShouldRecordEncounterDifferentiator(false, false, false, false, 0),
                "Non-equipment must not record");
            Require(!PersonalLootDedupRules.ShouldRecordEncounterDifferentiator(true, true, false, false, 0),
                "Spice must not record");
            Require(!PersonalLootDedupRules.ShouldRecordEncounterDifferentiator(true, false, true, false, 0),
                "Mastery token must not record");
            Require(!PersonalLootDedupRules.ShouldRecordEncounterDifferentiator(true, false, false, true, 0),
                "IgnoreDifferentiator must not record");
            Require(!PersonalLootDedupRules.ShouldRecordEncounterDifferentiator(true, false, false, false, 1),
                "Existing differentiator >= 1 must not increment again");
            Require(!PersonalLootDedupRules.ShouldRecordEncounterDifferentiator(true, false, false, true, false, 0),
                "Stackable passive must not record encounter differentiator");
            Console.WriteLine("PASS encounter-differentiator-rules");

            // 9. Stackable exact-copy passives preserve exact copy & skip dedup
            int[] stackableIds = new int[] {
                PersonalLootDedupRules.JunkId,
                PersonalLootDedupRules.JunkTruthId,
                PersonalLootDedupRules.GlassGuonStoneId,
                PersonalLootDedupRules.GoldJunkId
            };
            foreach (int sid in stackableIds)
                Require(PersonalLootDedupRules.IsStackableExactCopyPassive(sid), "Expected stackable passive id=" + sid);
            Require(!PersonalLootDedupRules.IsStackableExactCopyPassive(2031), "Ordinary id must not be stackable");
            plugin = Fresh();
            itemTable = GameManager.Instance.RewardManager.ItemsLootTable;
            PickupObject altGlass = Register(8001, 2, PickupObject.ItemQuality.COMMON, itemTable);
            plugin.equipTextBySlot[1] = "565,127,148,641";
            foreach (int sid in stackableIds)
            {
                PickupObject stackObj = Register(sid, 2, PickupObject.ItemQuality.COMMON, itemTable);
                PickupState stackState = CapturePickupState(stackObj);
                int beforeTraversals = itemTable.compileCalls;
                for (int r = 0; r < 4; r++)
                    Require(ReferenceEquals(stackState, plugin.RollPersonalRewardState(stackState, 1, "stack-" + sid)),
                        "Stackable passive must return exact copy reference id=" + sid);
                Require(itemTable.compileCalls == beforeTraversals, "Stackable exact copy should not traverse pool");
            }
            // Stackable candidate inside pool stays eligible even when already held/seen
            itemTable.items.Clear();
            PickupObject glassCandidate = Register(PersonalLootDedupRules.GlassGuonStoneId, 2, PickupObject.ItemQuality.COMMON, itemTable);
            PickupState commonSrc = CapturePickupState(altGlass);
            Require(plugin.RollPersonalRewardState(commonSrc, 1, "stackable-candidate").pickupId == PersonalLootDedupRules.GlassGuonStoneId,
                "Stackable candidate must stay selectable");
            Console.WriteLine("PASS stackable-exact-copy-passives");

            // 10. Resourceful Rat chest 4-piece exclusive set preserves exact copy without pool traversal
            int[] ratIds = new int[] {
                PersonalLootDedupRules.ElimentalerId,
                PersonalLootDedupRules.PartiallyEatenCheeseId,
                PersonalLootDedupRules.ResourcefulSackId,
                PersonalLootDedupRules.RatBootsId
            };
            foreach (int rid in ratIds)
                Require(PersonalLootDedupRules.IsRatChestExactCopyItem(rid), "Expected Rat chest exact-copy id=" + rid);
            Require(!PersonalLootDedupRules.IsRatChestExactCopyItem(2031), "Ordinary id must not be Rat chest exact-copy");
            plugin = Fresh();
            gunTable = GameManager.Instance.RewardManager.GunsLootTable;
            itemTable = GameManager.Instance.RewardManager.ItemsLootTable;
            Register(9001, 1, PickupObject.ItemQuality.S, gunTable);
            Register(9002, 2, PickupObject.ItemQuality.A, itemTable);
            Register(9003, 3, PickupObject.ItemQuality.A, itemTable);
            for (int rIdx = 0; rIdx < ratIds.Length; rIdx++)
            {
                int rid = ratIds[rIdx];
                byte rKind = rid == PersonalLootDedupRules.ElimentalerId ? (byte)1
                    : rid == PersonalLootDedupRules.RatBootsId ? (byte)2 : (byte)3;
                PickupObject.ItemQuality rQuality = rid == PersonalLootDedupRules.ElimentalerId
                    ? PickupObject.ItemQuality.S : PickupObject.ItemQuality.A;
                PickupObject ratObj = Register(rid, rKind, rQuality, rKind == 1 ? gunTable : itemTable);
                PickupState ratState = CapturePickupState(ratObj);
                int beforeGunCalls = gunTable.compileCalls;
                int beforeItemCalls = itemTable.compileCalls;
                for (int r = 0; r < 4; r++)
                    Require(ReferenceEquals(ratState, plugin.RollPersonalRewardState(ratState, 1, "rat-" + rid)),
                        "Rat chest item must return exact copy reference id=" + rid);
                Require(gunTable.compileCalls == beforeGunCalls && itemTable.compileCalls == beforeItemCalls,
                    "Rat chest exact copy must not traverse loot tables");
            }
            Console.WriteLine("PASS rat-chest-exact-copy-items");

            Console.WriteLine("SUMMARY PASS");
            return 0;
        }
    }
}

public static class PersonalLootDedupTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunDedupTests(); }
}
