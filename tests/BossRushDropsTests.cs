using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public class Object { }
    public class Component : Object
    {
        public GameObject gameObject;
        public T GetComponent<T>() where T : class { return gameObject != null ? gameObject.GetComponent<T>() : null; }
    }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        public readonly List<object> Components = new List<object>();
        public T GetComponent<T>() where T : class
        {
            for (int i = 0; i < Components.Count; i++)
            {
                T hit = Components[i] as T;
                if (hit != null) return hit;
            }
            return null;
        }
        public static GameObject Wrap(PickupObject pickup)
        {
            GameObject go = new GameObject();
            pickup.gameObject = go;
            go.Components.Add(pickup);
            return go;
        }
    }
    public static class Mathf
    {
        public static int Clamp(int v, int min, int max) { return v < min ? min : (v > max ? max : v); }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type t, string name)
        {
            return t == null ? null : t.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

public static class GlobalDungeonData
{
    public enum ValidTilesets { CASTLEGEON = 1, GUNGEON = 2 }
}

public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId = GlobalDungeonData.ValidTilesets.GUNGEON; }
public class Dungeon
{
    public int BossMasteryTokenItemId = 469;
    public bool HasGivenBossrushGun;
    public TileIndices tileIndices = new TileIndices();
}

public enum ContentSource { BASE = 0, EXCLUDED = 99 }
public enum GungeonFlags { ITEMSPECIFIC_AMMONOMICON_COMPLETE = 1 }

public class DungeonPrerequisite
{
    public bool Met = true;
    public bool CheckConditionsFulfilled() { return Met; }
}

public class EncounterTrackable : UnityEngine.MonoBehaviour
{
    public bool Met = true;
    public bool PrerequisitesMet() { return Met; }
}

public class PickupObject : UnityEngine.MonoBehaviour
{
    public enum ItemQuality { EXCLUDED = -100, SPECIAL = -50, COMMON = 0, D = 1, C = 2, B = 3, A = 4, S = 5 }
    public int PickupObjectId;
    public ItemQuality quality = ItemQuality.B;
    public ContentSource contentSource = ContentSource.BASE;
    public bool IsEligible = true;
}

public class Gun : PickupObject { }
public class ContentTeaserGun : Gun { }
public class PassiveItem : PickupObject { }
public class SpiceItem : PassiveItem { }
public class ContentTeaserItem : PassiveItem { }
public class PlayerItem : PickupObject { }
public class PlayerController : UnityEngine.MonoBehaviour { }

public static class GlobalItemIds
{
    public const int Spice = 276;
    public const int UnfinishedGun = 83;
    public const int FinishedGun = 762;
}

public class WeightedGameObject
{
    public UnityEngine.GameObject gameObject;
    public float weight = 1f;
    public DungeonPrerequisite[] additionalPrerequisites;
}

public class GenericLootTable
{
    public readonly List<WeightedGameObject> Items = new List<WeightedGameObject>();
    public List<WeightedGameObject> GetCompiledRawItems() { return Items; }
}

public class LootData
{
    public GenericLootTable lootTable;
}

public class RewardPedestal : UnityEngine.MonoBehaviour
{
    public bool IsBossRewardPedestal;
    public bool UsesSpecificItem;
    public PickupObject contents;
    public LootData lootTable;
}

public class FloorRewardData
{
    public PickupObject.ItemQuality ForcedQuality = PickupObject.ItemQuality.B;
    public PickupObject.ItemQuality GetRandomBossTargetQuality() { return ForcedQuality; }
}

public class RewardManager
{
    public GenericLootTable GunsLootTable = new GenericLootTable();
    public GenericLootTable ItemsLootTable = new GenericLootTable();
    public FloorRewardData CurrentRewardData = new FloorRewardData();
    public float ItemVsGunChanceBossReward = 0.625f;
    public int GetRewardObjectBossStyleCalls;
    public UnityEngine.GameObject NextBossStyleReward;
    public bool NextBossStyleSetsHasGivenGun;

    public UnityEngine.GameObject GetRewardObjectBossStyle(PlayerController player)
    {
        GetRewardObjectBossStyleCalls++;
        if (NextBossStyleSetsHasGivenGun && GameManager.Instance != null && GameManager.Instance.Dungeon != null)
            GameManager.Instance.Dungeon.HasGivenBossrushGun = true;
        return NextBossStyleReward;
    }
}

public class FloorRewardManifest
{
    public List<PickupObject> PregeneratedBossRewards = new List<PickupObject>();
    public List<PickupObject> PregeneratedBossRewardsGunsOnly = new List<PickupObject>();
    private int m_bossIndex;
    private int m_bossGunIndex;

    public void SetIndices(int bossIndex, int bossGunIndex)
    {
        m_bossIndex = bossIndex;
        m_bossGunIndex = bossGunIndex;
    }
}

public static class PickupObjectDatabase
{
    public static bool HasInstance = true;
    public static readonly Dictionary<int, PickupObject> ById = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id)
    {
        PickupObject p;
        return ById.TryGetValue(id, out p) ? p : null;
    }
}

public class GameStatsManager
{
    public static bool HasInstance = true;
    public static GameStatsManager Instance = new GameStatsManager();
    public bool IsRainbowRun;
    public bool GetFlag(GungeonFlags flag) { return false; }
}

public class GameManager
{
    public enum GameMode { NORMAL = 0, BOSSRUSH = 1, SUPERBOSSRUSH = 2 }
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public GameMode CurrentGameMode = GameMode.BOSSRUSH;
    public Dungeon Dungeon = new Dungeon();
    public Dungeon BestGenerationDungeonPrefab = new Dungeon();
    public RewardManager RewardManager = new RewardManager();
}

namespace EtgMultiplayer
{
    public static class PersonalLootDedupRules
    {
        public static bool IsStackableExactCopyPassive(int id) { return id == 276 || id == 127; }
        public static bool IsRatChestExactCopyItem(int id) { return id == 662; }
        public static List<int> SelectCandidatePool(
            List<int> freshUnseenUnowned, List<int> freshUnowned,
            List<int> unseenUnowned, List<int> unowned,
            List<int> freshPool, List<int> pool)
        {
            if (freshUnseenUnowned != null && freshUnseenUnowned.Count > 0) return freshUnseenUnowned;
            if (freshUnowned != null && freshUnowned.Count > 0) return freshUnowned;
            if (unseenUnowned != null && unseenUnowned.Count > 0) return unseenUnowned;
            if (unowned != null && unowned.Count > 0) return unowned;
            if (freshPool != null && freshPool.Count > 0) return freshPool;
            return pool;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted = true;
        public bool IsClient;
        public uint sessionEpoch = 7u;
        public int hostFloorCounter = 1;

        private readonly Dictionary<string, Dictionary<int, int>> personalRewardRolls = new Dictionary<string, Dictionary<int, int>>();
        private readonly Dictionary<int, HashSet<int>> personalSlotSeenPickups = new Dictionary<int, HashSet<int>>();
        public readonly Dictionary<int, HashSet<int>> TestOwnedBySlot = new Dictionary<int, HashSet<int>>();
        public readonly List<string> Logs = new List<string>();

        private sealed class PickupState
        {
            public int pickupId;
            public byte kind;
        }

        private sealed class PersonalLootTemplate
        {
            public PickupState state;
            public string token;
            public bool bossReward;
            public RewardPedestal pedestal;
            public byte pedestalVariant;
        }

        private void LogBoth(string message) { Logs.Add(message); }
        private static void SyncHostLootPlayerDifferentiators(PlayerController player) { }

        private void CollectPersonalSlotOwnedIds(int slot, HashSet<int> owned)
        {
            HashSet<int> set;
            if (TestOwnedBySlot.TryGetValue(slot, out set))
                foreach (int id in set) owned.Add(id);
        }

        private static byte EquipmentKind(PickupObject pickup)
        {
            if (pickup is Gun) return 1;
            if (pickup is PassiveItem) return 2;
            if (pickup is PlayerItem) return 3;
            return 0;
        }

        private static bool RolledForAnySlot(Dictionary<int, int> rolled, int pickupId)
        {
            if (rolled == null) return false;
            foreach (int existing in rolled.Values)
                if (existing == pickupId) return true;
            return false;
        }

        private static PickupState CapturePickupState(PickupObject pickup)
        {
            if (pickup == null) return null;
            byte kind = (byte)(pickup is Gun ? 1 : (pickup is PassiveItem ? 2 : 3));
            return new PickupState { pickupId = pickup.PickupObjectId, kind = kind };
        }

        private static int checks;
        private static int failures;

        private static void Check(bool cond, string message)
        {
            checks++;
            if (!cond)
            {
                failures++;
                Console.WriteLine("FAIL: " + message);
            }
        }

        private static Gun AddGun(int id, PickupObject.ItemQuality q)
        {
            Gun g = new Gun { PickupObjectId = id, quality = q };
            PickupObjectDatabase.ById[id] = g;
            GameManager.Instance.RewardManager.GunsLootTable.Items.Add(
                new WeightedGameObject { gameObject = UnityEngine.GameObject.Wrap(g), weight = 1f });
            return g;
        }

        private static PassiveItem AddPassive(int id, PickupObject.ItemQuality q)
        {
            PassiveItem p = new PassiveItem { PickupObjectId = id, quality = q };
            PickupObjectDatabase.ById[id] = p;
            GameManager.Instance.RewardManager.ItemsLootTable.Items.Add(
                new WeightedGameObject { gameObject = UnityEngine.GameObject.Wrap(p), weight = 1f });
            return p;
        }

        public static int Main()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;

            // Populate guns & passives across B/C/A qualities
            Gun g1 = AddGun(10, PickupObject.ItemQuality.B);
            Gun g2 = AddGun(11, PickupObject.ItemQuality.B);
            Gun g3 = AddGun(12, PickupObject.ItemQuality.C);
            Gun g4 = AddGun(13, PickupObject.ItemQuality.B);
            AddGun(14, PickupObject.ItemQuality.A);
            PassiveItem p1 = AddPassive(200, PickupObject.ItemQuality.B);
            PassiveItem p2 = AddPassive(201, PickupObject.ItemQuality.B);
            PassiveItem p3 = AddPassive(202, PickupObject.ItemQuality.C);
            PassiveItem p4 = AddPassive(203, PickupObject.ItemQuality.A);
            PassiveItem mastery = new PassiveItem { PickupObjectId = 469, quality = PickupObject.ItemQuality.A };
            PickupObjectDatabase.ById[469] = mastery;
            PassiveItem spice = new PassiveItem { PickupObjectId = GlobalItemIds.Spice, quality = PickupObject.ItemQuality.A };
            PickupObjectDatabase.ById[GlobalItemIds.Spice] = spice;

            // Case 1: Normal-mode 9-pedestal OOB guard
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.NORMAL;
            FloorRewardManifest manifest = new FloorRewardManifest();
            manifest.PregeneratedBossRewardsGunsOnly.Add(g1);
            manifest.PregeneratedBossRewards.Add(p1);
            manifest.SetIndices(0, 0);
            PickupObject manifestResult = g2;
            Check(FloorRewardManifestGetNextBossRewardPrefix(manifest, true, ref manifestResult),
                "normal-mode in-bounds gun index passes through");
            Check(FloorRewardManifestGetNextBossRewardPrefix(manifest, false, ref manifestResult),
                "normal-mode in-bounds item index passes through");

            manifest.SetIndices(5, 5);
            manifestResult = g2;
            Check(!FloorRewardManifestGetNextBossRewardPrefix(manifest, true, ref manifestResult) && manifestResult == null,
                "normal-mode OOB gun index returns false with null result instead of throwing");
            manifestResult = p2;
            Check(!FloorRewardManifestGetNextBossRewardPrefix(manifest, false, ref manifestResult) && manifestResult == null,
                "normal-mode OOB item index returns false with null result instead of throwing");

            GameManager.Instance.CurrentGameMode = GameManager.GameMode.BOSSRUSH;
            Check(FloorRewardManifestGetNextBossRewardPrefix(manifest, true, ref manifestResult),
                "bossrush mode does not intercept FloorRewardManifest.GetNextBossReward");

            // Case 2: Host Boss Rush RewardPedestal.DetermineContents Prefix
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.NORMAL;
            RewardPedestal normalPed = new RewardPedestal { IsBossRewardPedestal = true };
            GameManager.Instance.RewardManager.GetRewardObjectBossStyleCalls = 0;
            GameManager.Instance.RewardManager.NextBossStyleReward = g1.gameObject;
            GameManager.Instance.RewardManager.NextBossStyleSetsHasGivenGun = true;
            RewardPedestalDetermineContentsPrefix(normalPed, new PlayerController());
            Check(normalPed.contents == null && GameManager.Instance.RewardManager.GetRewardObjectBossStyleCalls == 0,
                "normal mode does not call GetRewardObjectBossStyle in DetermineContents Prefix");

            GameManager.Instance.CurrentGameMode = GameManager.GameMode.BOSSRUSH;
            GameManager.Instance.Dungeon.HasGivenBossrushGun = false;
            plugin.bossRushGunGivenBySlot[0] = false;
            RewardPedestal brPed = new RewardPedestal { IsBossRewardPedestal = true };
            RewardPedestalDetermineContentsPrefix(brPed, new PlayerController());
            Check(brPed.contents == g1 && GameManager.Instance.RewardManager.GetRewardObjectBossStyleCalls == 1
                && plugin.bossRushGunGivenBySlot[0],
                "bossrush host pedestal pre-fills contents via GetRewardObjectBossStyle and marks slot 0 gun given");

            // Case 3: Client Boss Rush hard guarantee on first pedestal of floor + floor reset
            plugin.ResetHostFloorBossRushDrops();
            PickupState hostPassive = new PickupState { pickupId = p1.PickupObjectId, kind = 2 };
            PersonalLootTemplate tpl1 = new PersonalLootTemplate
            {
                state = hostPassive,
                token = "pedestal:1:1",
                bossReward = true,
                pedestal = new RewardPedestal { IsBossRewardPedestal = true },
                pedestalVariant = 1
            };
            Check(ShouldUseBossStyleIndependentRoll(tpl1, hostPassive),
                "bossrush regular boss pedestal qualifies for boss-style independent roll");

            PickupState slot1Roll1 = plugin.RollBossPedestalPersonalState(hostPassive, 1, "pedestal:1:1");
            Check(slot1Roll1 != null && slot1Roll1.kind == 1 && plugin.bossRushGunGivenBySlot[1],
                "slot 1 first boss pedestal on floor 1 hard-guarantees a gun even when host got a passive");

            // Case 4: hostCommittedGunsBySlot updates EstimateSlotGunCountModified & avoids duplicate guns
            Check(plugin.EstimateSlotGunCountModified(1) == 1, "slot 1 starts with estimated gun count 1");
            plugin.RecordHostPickupCommittedBossRush(1, new PickupState { pickupId = g1.PickupObjectId, kind = 1 });
            plugin.RecordHostPickupCommittedBossRush(1, new PickupState { pickupId = g2.PickupObjectId, kind = 1 });
            plugin.RecordHostPickupCommittedBossRush(1, new PickupState { pickupId = g3.PickupObjectId, kind = 1 });
            plugin.RecordHostPickupCommittedBossRush(1, new PickupState { pickupId = p1.PickupObjectId, kind = 2 }); // passive ignored
            Check(plugin.EstimateSlotGunCountModified(1) == 3,
                "hostCommittedGunsBySlot tracks committed guns (ignoring passives) for soft priority estimation");

            // With ItemVsGunChanceBossReward = 1.0 and gunCount >= 3, second pedestal on same floor rolls a passive
            GameManager.Instance.RewardManager.ItemVsGunChanceBossReward = 1.0f;
            PickupState slot1Roll2 = plugin.RollBossPedestalPersonalState(hostPassive, 1, "pedestal:1:2");
            Check(slot1Roll2 != null && slot1Roll2.kind == 2,
                "slot 1 second boss pedestal on same floor uses soft probability and can roll passive");

            // Floor 2 reset clears bossRushGunGivenBySlot but keeps hostCommittedGunsBySlot across floors
            plugin.hostFloorCounter = 2;
            plugin.ResetHostFloorBossRushDrops();
            Check(!plugin.bossRushGunGivenBySlot[1] && plugin.EstimateSlotGunCountModified(1) == 3,
                "floor 2 reset clears per-floor gun guarantee while retaining cross-floor committed gun count");
            PickupState slot1Floor2 = plugin.RollBossPedestalPersonalState(hostPassive, 1, "pedestal:2:1");
            Check(slot1Floor2 != null && slot1Floor2.kind == 1 && slot1Floor2.pickupId == g4.PickupObjectId,
                "floor 2 first pedestal hard-guarantees gun and excludes already-committed guns g1/g2/g3");

            // New run (floor 1) clears hostCommittedGunsBySlot
            plugin.hostFloorCounter = 1;
            plugin.ResetHostFloorBossRushDrops();
            Check(plugin.EstimateSlotGunCountModified(1) == 1,
                "new run floor 1 reset clears hostCommittedGunsBySlot");

            // Case 5: Exemptions (Master Round, Spice, UsesSpecificItem, Normal mode)
            PickupState masteryState = new PickupState { pickupId = 469, kind = 2 };
            Check(!ShouldUseBossStyleIndependentRoll(tpl1, masteryState),
                "Master Round pedestal is exempt from boss-style independent roll");
            PickupState spiceState = new PickupState { pickupId = GlobalItemIds.Spice, kind = 2 };
            Check(plugin.RollBossPedestalPersonalState(spiceState, 2, "pedestal:1:spice") == spiceState,
                "Spice is exempt from boss-style independent roll");
            PersonalLootTemplate specificTpl = new PersonalLootTemplate
            {
                state = hostPassive,
                token = "pedestal:1:spec",
                bossReward = true,
                pedestal = new RewardPedestal { IsBossRewardPedestal = true, UsesSpecificItem = true },
                pedestalVariant = 1
            };
            Check(!ShouldUseBossStyleIndependentRoll(specificTpl, hostPassive),
                "UsesSpecificItem pedestal is exempt from boss-style independent roll");
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.NORMAL;
            Check(!ShouldUseBossStyleIndependentRoll(tpl1, hostPassive),
                "Normal mode does not trigger boss-style independent roll");

            Console.WriteLine("BOSSRUSH-DROPS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
