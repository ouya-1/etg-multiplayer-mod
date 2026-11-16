using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public static implicit operator bool(Object value) { return !ReferenceEquals(value, null); } }
    public class GameObject : Object { }
    public class Transform { public Vector3 position; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 up { get { return new Vector2(0, 1); } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public Vector2 normalized { get { return this; } }
        public static Vector2 operator *(Vector2 value, float factor) { return new Vector2(value.x * factor, value.y * factor); }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public Vector3 ToVector3ZUp(float height) { return new Vector3(x, y, height); }
        public Vector3 ToVector3ZisY() { return new Vector3(x, y, y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public Vector2 XY() { return new Vector2(x, y); }
    }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Clamp(float value, float lower, float upper) { return Math.Max(lower, Math.Min(upper, value)); }
        public static int RoundToInt(float value) { return (int)Math.Round(value, MidpointRounding.ToEven); }
    }
    public static class Random
    {
        private static Queue<float> values = new Queue<float>();
        public static int Calls;
        public static int RangeValue = 2;
        public static void Reset(params float[] draws) { values = new Queue<float>(draws); Calls = 0; RangeValue = 2; }
        public static float value { get { Calls++; return values.Dequeue(); } }
        public static int Range(int lower, int upper) { Calls++; return RangeValue; }
    }
    public struct Color { public static Color yellow; }
    public static class Debug { public static void Log(string message) { } }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public Vector3 ToVector3() { return new Vector3(x, y, 0); }
    public Vector2 ToCenterVector2() { return new Vector2(x + .5f, y + .5f); }
}
public class SevenLeafCloverItem { }
public class AmazingChestAheadItem { }
public class BankBagItem { }
public class ChamberOfEvilItem { }
public partial class PassiveItem
{
    public static readonly Dictionary<PlayerController, Dictionary<Type, int>> ActiveFlagItems = new Dictionary<PlayerController, Dictionary<Type, int>>();
}
public class PlayerStats
{
    public enum StatType { Coolness = 4, Curse = 14, MoneyMultiplierFromEnemies = 30 }
    public float coolness, curse, money = 1;
    public float GetStatValue(StatType stat) { return stat == StatType.Coolness ? coolness : stat == StatType.Curse ? curse : money; }
}
public class PlayerController : UnityEngine.Object
{
    public readonly PlayerStats stats = new PlayerStats();
    public bool IsDarkSoulsHollow, IsGhost, CharacterUsesRandomGuns;
    public float AdditionalChestSpawnChance;
    public int NumRoomsCleared;
    public Vector2 CenterPosition;
}
public class GameManager
{
    public static GameManager Instance;
    public enum LevelOverrideState { NONE, FOYER, END_TIMES, CHARACTER_PAST }
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public LevelOverrideState CurrentLevelOverrideState;
    public GameType CurrentGameType;
    public GameMode CurrentGameMode;
    public bool IsFoyer, InTutorial;
    public int CurrentFloor = 1;
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public PlayerController[] AllPlayers;
    public readonly RewardManager RewardManager = new RewardManager();
    public readonly Dungeon Dungeon = new Dungeon();
}
public class RewardManager { public readonly FloorRewardData CurrentRewardData = new FloorRewardData(); }
public class FloorRewardData
{
    public float ChestSystem_ChestChanceLowerBound = 1, ChestSystem_ChestChanceUpperBound = 1;
    public float PercentOfRoomClearRewardsThatAreChests = .15f;
    public object SingleItemRewardTable = new object();
    public int MinMetaCurrencyFromBoss = 2, MaxMetaCurrencyFromBoss = 2;
}
public static class GlobalDungeonData { public enum ValidTilesets { CASTLEGEON, HELLGEON, RATGEON, FORGEGEON } }
public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
public class CurrencyWeights { public int amount = 2; public int SelectByWeight() { return amount; } }
public class GenericCurrencyDropSettings { public readonly CurrencyWeights blackPhantomCoinDropChances = new CurrencyWeights(); }
public class SharedSettings
{
    public readonly GenericCurrencyDropSettings currencyDropSettings = new GenericCurrencyDropSettings();
    public readonly List<int> ordinary = new List<int>();
    public List<GameObject> GetCurrencyToDrop(int amount) { ordinary.Add(amount); return new List<GameObject>(); }
}
public class Dungeon
{
    public readonly TileIndices tileIndices = new TileIndices();
    public readonly SharedSettings sharedSettingsPrefab = new SharedSettings();
    public int missedRewards;
    public void InformRoomCleared(bool rewardDropped, bool rewardIsChest) { if (!rewardDropped) missedRewards++; }
}
public static class MetaInjectionData { public static bool ForceEarlyChest; }
public static class BraveUtility
{
    public enum LogVerbosity { IMPORTANT }
    public static void Log(string message, Color color, LogVerbosity verbosity) { }
    public static Vector2 GetMajorAxis(Vector2 value) { return value; }
}
public static class BraveResources { public static object Load(string path) { return new GameObject(); } }
public static class LootEngine
{
    public enum AmmoDropType { DEFAULT_AMMO, SPREAD_AMMO }
    public static readonly List<int> meta = new List<int>();
    public static bool DoAmmoClipCheck(FloorRewardData data, out AmmoDropType AmmoToDrop) { AmmoToDrop = AmmoDropType.DEFAULT_AMMO; return false; }
    public static void SpawnItem(GameObject item, Vector3 position, Vector2 direction, float force, bool invalidUntilGrounded, bool doDefaultItemPoof) { }
    public static void SpawnCurrency(Vector2 position, int amount, bool isMetaCurrency, Vector2 direction, float variance, float startingZForce, float height)
    { if (!isMetaCurrency) throw new InvalidOperationException("Unexpected ordinary SpawnCurrency boundary"); meta.Add(amount); }
}
public enum ChallengeModeType { Normal, ChallengeMegaMode }
public class ChallengeManager
{
    public static bool CHALLENGE_MODE_ACTIVE;
    public static ChallengeManager Instance = new ChallengeManager();
    public ChallengeModeType ChallengeMode;
}
public class HealthHaver { public bool IsBoss, IsSubboss; }
public class SpeculativeRigidbody : UnityEngine.Object { public Vector2 UnitCenter; public float UnitBottom; }
public class ActorBase
{
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly Transform transform = new Transform();
    public SpeculativeRigidbody specRigidbody;
}
public partial class AIActor : ActorBase
{
    public bool SpawnLootAtRewardChestPos, HasDamagedPlayer, IsBlackPhantom;
    public bool CanDropCurrency = true;
    public int AssignedCurrencyToDrop = 5;
    public float AdditionalSingleCoinDropChance;
    public RoomHandler parentRoom = new RoomHandler();
    public RoomHandler ParentRoom { get { return parentRoom; } }
    public void RunPinata(int additionalMetas = 0) { HandleLootPinata(additionalMetas); }
}
namespace Dungeonator
{
    public static class PrototypeDungeonRoom
    {
        public enum RoomCategory { NORMAL, REWARD, BOSS }
        public enum RoomBossSubCategory { NONE, FLOOR_BOSS }
    }
    public class RuntimePrototypeData { public IntVector2 rewardChestSpawnPosition; }
    public class RoomArea
    {
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
        public PrototypeDungeonRoom.RoomBossSubCategory PrototypeRoomBossSubcategory;
        public readonly RuntimePrototypeData runtimePrototypeData = new RuntimePrototypeData();
        public Vector2 UnitBottomLeft;
    }
    public partial class RoomHandler
    {
        public bool m_hasGivenReward, PreventStandardRoomReward, RewardSelected, RewardIsSingle, OtherBoss;
        public bool PlayerHasTakenDamageInThisRoom = true;
        public static bool HasGivenRoomChestRewardThisRun;
        public static int NumberOfRoomsToPreventChestSpawning = 2;
        public int distanceFromEntrance = 5, bossRewards;
        public readonly RoomArea area = new RoomArea();
        public void HandleBossClearReward() { bossRewards++; }
        public bool HasOtherBoss(AIActor actor) { return OtherBoss; }
        public IntVector2 GetBestRewardLocation(IntVector2 size) { return new IntVector2(); }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, hosting = true, IsClient;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private static int checks, failures, errors;
        private static void Check(bool valid, string name) { checks++; if (!valid) failures++; Console.WriteLine((valid ? "PASS " : "FAIL ") + name); }
        private static EtgMultiplayerPlugin Fresh()
        {
            PassiveItem.ActiveFlagItems.Clear(); LootEngine.meta.Clear();
            MetaInjectionData.ForceEarlyChest = false; RoomHandler.HasGivenRoomChestRewardThisRun = false;
            ChallengeManager.CHALLENGE_MODE_ACTIVE = false;
            PlayerController player = new PlayerController();
            GameManager.Instance = new GameManager { PrimaryPlayer = player, SecondaryPlayer = new PlayerController(), AllPlayers = new[] { player } };
            UnityEngine.Random.Reset(0, .4f);
            return Instance = new EtgMultiplayerPlugin();
        }
        private Peer Report(int slot, byte flags, uint sequence = 1)
        {
            Peer peer;
            if (!peers.TryGetValue(slot, out peer)) { peer = new Peer { assignedSlot = slot }; peers.Add(slot, peer); }
            byte[] packet = new byte[12];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgCloverReport; packet[5] = (byte)slot; packet[6] = flags; packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            HandleCloverReport(packet, peer);
            return peer;
        }
        private static void Local(Type type, int count)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (!PassiveItem.ActiveFlagItems.ContainsKey(player)) PassiveItem.ActiveFlagItems.Add(player, new Dictionary<Type, int>());
            PassiveItem.ActiveFlagItems[player][type] = count;
        }
        private static RoomHandler Room(float ratio, params float[] draws)
        {
            GameManager.Instance.RewardManager.CurrentRewardData.PercentOfRoomClearRewardsThatAreChests = ratio;
            UnityEngine.Random.Reset(draws);
            RoomHandler room = new RoomHandler(); room.HandleRoomClearReward(); return room;
        }
        private static int Coins(AIActor actor)
        {
            GameManager.Instance.Dungeon.sharedSettingsPrefab.ordinary.Clear(); LootEngine.meta.Clear();
            actor.RunPinata(); return GameManager.Instance.Dungeon.sharedSettingsPrefab.ordinary.Sum();
        }
        private static void RoomCases()
        {
            EtgMultiplayerPlugin plugin = Fresh();
            RoomHandler room = Room(.15f, 0, .4f);
            Check(room.RewardSelected && room.RewardIsSingle && UnityEngine.Random.Calls == 2, "room no ring retains native item result and two draws");
            Peer peer = plugin.Report(1, ChestFriendshipHoldingFlag);
            Check(peer.hasChestFriendship && !peer.hasBankBag && peer.cloverSequence == 1, "report receiver supplies ring consumer flag");
            room = Room(.15f, 0, .4f);
            Check(room.RewardSelected && !room.RewardIsSingle && UnityEngine.Random.Calls == 2, "room remote ring preserves native half minimum");
            room = Room(.4f, 0, .7f);
            Check(room.RewardSelected && !room.RewardIsSingle, "room remote ring doubles ratio above minimum");
            plugin.Report(2, ChestFriendshipHoldingFlag); Local(typeof(AmazingChestAheadItem), 3);
            room = Room(.15f, 0, .55f);
            Check(room.RewardIsSingle && UnityEngine.Random.Calls == 2, "room local and multiple remote rings apply once");
            plugin = Fresh(); Local(typeof(AmazingChestAheadItem), 1);
            Check(!Room(.15f, 0, .4f).RewardIsSingle, "room local ring retains native effect");
            plugin = Fresh(); plugin.Report(1, CloverHoldingFlag | BankBagHoldingFlag);
            Check(Room(.15f, 0, .4f).RewardIsSingle, "room unrelated report bits do not grant ring");
            plugin.Report(1, ChestFriendshipHoldingFlag, 2); plugin.Report(1, 0, 3);
            Check(Room(.15f, 0, .4f).RewardIsSingle, "room newer cleared report removes remote effect");
            plugin.Report(1, ChestFriendshipHoldingFlag, 4);
            FloorRewardData data = GameManager.Instance.RewardManager.CurrentRewardData;
            data.ChestSystem_ChestChanceLowerBound = .1f; data.ChestSystem_ChestChanceUpperBound = .1f;
            room = Room(.15f, .2f);
            Check(!room.RewardSelected && UnityEngine.Random.Calls == 1 && GameManager.Instance.Dungeon.missedRewards == 1,
                "room ring does not change prior reward probability");
            data.ChestSystem_ChestChanceLowerBound = 1; data.ChestSystem_ChestChanceUpperBound = 1;
            data.SingleItemRewardTable = null;
            room = Room(.15f, 0);
            Check(room.RewardSelected && !room.RewardIsSingle && UnityEngine.Random.Calls == 1, "room missing item table skips ratio draw");
            data.SingleItemRewardTable = new object();
            UnityEngine.Random.Reset(); room = new RoomHandler { PreventStandardRoomReward = true }; room.HandleRoomClearReward();
            Check(!room.RewardSelected && UnityEngine.Random.Calls == 0, "room prevented reward exits before ratio");
            room = new RoomHandler(); room.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.BOSS;
            room.area.PrototypeRoomBossSubcategory = PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS; room.HandleRoomClearReward();
            Check(room.bossRewards == 1 && !room.RewardSelected && UnityEngine.Random.Calls == 0, "room floor boss bypasses ordinary ratio");
            plugin = Fresh(); plugin.Report(1, ChestFriendshipHoldingFlag); Local(typeof(ChamberOfEvilItem), 1);
            data = GameManager.Instance.RewardManager.CurrentRewardData; data.ChestSystem_ChestChanceLowerBound = .1f; data.ChestSystem_ChestChanceUpperBound = .1f;
            GameManager.Instance.PrimaryPlayer.stats.curse = 20;
            room = Room(.15f, .3f, .9f);
            Check(room.RewardSelected && UnityEngine.Random.Calls == 2, "room Chamber retains native curse branch");
        }
        private static void CoinCases()
        {
            foreach (bool boss in new[] { true, false })
            {
                string kind = boss ? "boss" : "nonboss";
                EtgMultiplayerPlugin plugin = Fresh(); AIActor actor = new AIActor(); actor.healthHaver.IsBoss = boss;
                Check(Coins(actor) == 5, kind + " native ordinary base is preserved");
                Peer peer = plugin.Report(1, BankBagHoldingFlag);
                Check(peer.hasBankBag && !peer.hasChestFriendship, kind + " report receiver supplies bag flag");
                Check(Coins(actor) == 10, kind + " remote bag doubles ordinary coins once");
                Check(LootEngine.meta.Sum() == (boss ? 2 : 0), kind + " bag does not multiply meta currency");
                plugin.Report(2, BankBagHoldingFlag); Local(typeof(BankBagItem), 3);
                Check(Coins(actor) == 10, kind + " local and multiple remote bags still double once");
                PassiveItem.ActiveFlagItems.Clear();
                GameManager.Instance.PrimaryPlayer.stats.money = 1.25f;
                GameManager.Instance.SecondaryPlayer.stats.money = 1.25f;
                GameManager.Instance.AllPlayers = new[] { GameManager.Instance.PrimaryPlayer, GameManager.Instance.SecondaryPlayer };
                Check(Coins(actor) == 15, kind + " bag precedes separate per player stat30 rounding");
                GameManager.Instance.PrimaryPlayer.IsDarkSoulsHollow = true;
                Check(Coins(actor) == 0 && LootEngine.meta.Count == 0, kind + " living hollow suppresses currency before bag");
                GameManager.Instance.PrimaryPlayer.IsGhost = true;
                Check(Coins(actor) == 15, kind + " ghost hollow does not suppress ordinary currency");
                plugin.Report(1, 0, 2); plugin.Report(2, 0, 2);
                Check(Coins(actor) == 8, kind + " cleared bag reports leave native sequential rounding");
                Local(typeof(BankBagItem), 1);
                Check(Coins(actor) == 15, kind + " local bag still works without remote holder");
                plugin = Fresh(); plugin.Report(1, CloverHoldingFlag | ChestFriendshipHoldingFlag);
                actor = new AIActor(); actor.healthHaver.IsBoss = boss;
                Check(Coins(actor) == 5, kind + " unrelated report bits do not grant bag");
            }
            EtgMultiplayerPlugin endpoint = Fresh(); endpoint.Report(1, BankBagHoldingFlag);
            AIActor enemy = new AIActor { HasDamagedPlayer = true };
            Check(Coins(enemy) == 0, "nonboss damage gate remains before bag");
            enemy.HasDamagedPlayer = false; enemy.CanDropCurrency = false;
            Check(Coins(enemy) == 0, "nonboss currency eligibility remains before bag");
            enemy.AdditionalSingleCoinDropChance = .5f; enemy.IsBlackPhantom = true;
            UnityEngine.Random.Reset(.25f);
            Check(Coins(enemy) == 6 && UnityEngine.Random.Calls == 1, "nonboss extra and black phantom coins precede bag");
            endpoint = Fresh(); endpoint.Report(1, BankBagHoldingFlag);
            AIActor bossActor = new AIActor(); bossActor.healthHaver.IsBoss = true;
            GameManager.Instance.Dungeon.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.HELLGEON;
            Check(Coins(bossActor) == 0 && LootEngine.meta.Count == 0, "boss hell route suppresses both currency kinds");
            GameManager.Instance.Dungeon.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.CASTLEGEON;
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.BOSSRUSH;
            Check(Coins(bossActor) == 0 && LootEngine.meta.Count == 0, "boss rush suppresses both currency kinds");
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.NORMAL; bossActor.parentRoom.OtherBoss = true;
            Check(Coins(bossActor) == 0, "remaining boss does not enter nonboss payout");
            bossActor.parentRoom.OtherBoss = false; GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.CHARACTER_PAST;
            UnityEngine.Random.Reset();
            Check(Coins(bossActor) == 0 && UnityEngine.Random.Calls == 0, "pinata excluded route exits without random draw");
        }
        private static void RoleCases()
        {
            foreach (string mode in new[] { "offline", "client", "nonhost", "timeout", "recovery", "transport", "unassigned" })
            {
                EtgMultiplayerPlugin plugin = Fresh(); Peer peer = plugin.Report(1, ChestFriendshipHoldingFlag | BankBagHoldingFlag);
                if (mode == "offline") plugin.sessionStarted = false;
                if (mode == "client") plugin.IsClient = true;
                if (mode == "nonhost") plugin.hosting = false;
                if (mode == "timeout") peer.lastRx = PeerTimeout;
                if (mode == "recovery") peer.recoveryRequired = true;
                if (mode == "transport") peer.transportRecoveryPending = true;
                if (mode == "unassigned") peer.assignedSlot = 0;
                Check(Room(.15f, 0, .4f).RewardIsSingle && Coins(new AIActor()) == 5, "consumer native fallback " + mode);
            }
        }
        private static void InspectNativeIl(string path)
        {
            Dictionary<string, System.Reflection.Emit.OpCode> opcodes = typeof(System.Reflection.Emit.OpCodes).GetFields(BindingFlags.Static | BindingFlags.Public)
                .Where(field => field.FieldType == typeof(System.Reflection.Emit.OpCode))
                .Select(field => (System.Reflection.Emit.OpCode)field.GetValue(null)).ToDictionary(opcode => opcode.Name);
            MethodInfo getter = AccessTools.Method(typeof(PassiveItem), "IsFlagSetAtAll");
            MethodInfo fromHandle = AccessTools.Method(typeof(Type), "GetTypeFromHandle");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "WorldRewardPassiveFlag");
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path))
            {
                foreach (bool actor in new[] { false, true })
                {
                    string typeName = actor ? "AIActor" : "Dungeonator.RoomHandler";
                    string methodName = actor ? "HandleLootPinata" : "HandleRoomClearReward";
                    string targetName = actor ? "BankBagItem" : "AmazingChestAheadItem";
                    MethodDefinition method = assembly.MainModule.GetType(typeName).Methods.Single(candidate => candidate.Name == methodName);
                    List<CodeInstruction> input = new List<CodeInstruction>(); List<int> targets = new List<int>(); List<int> chambers = new List<int>();
                    foreach (Mono.Cecil.Cil.Instruction instruction in method.Body.Instructions)
                    {
                        object operand = instruction.Operand;
                        TypeReference token = operand as TypeReference;
                        if (token != null && token.Name == targetName) operand = actor ? typeof(BankBagItem) : typeof(AmazingChestAheadItem);
                        if (token != null && token.Name == "ChamberOfEvilItem") operand = typeof(ChamberOfEvilItem);
                        MethodReference called = operand as MethodReference;
                        if (called != null && called.DeclaringType.FullName == "System.Type" && called.Name == "GetTypeFromHandle") operand = fromHandle;
                        if (called != null && called.DeclaringType.Name == "PassiveItem" && called.Name == "IsFlagSetAtAll")
                        {
                            operand = getter;
                            TypeReference flag = instruction.Previous.Previous.Operand as TypeReference;
                            MethodReference conversion = instruction.Previous.Operand as MethodReference;
                            bool anchored = instruction.Previous.Previous.OpCode == Mono.Cecil.Cil.OpCodes.Ldtoken
                                && conversion != null && conversion.DeclaringType.FullName == "System.Type" && conversion.Name == "GetTypeFromHandle";
                            if (flag != null && flag.Name == targetName) { Check(anchored, methodName + " native target IL anchor " + targets.Count); targets.Add(input.Count); }
                            if (flag != null && flag.Name == "ChamberOfEvilItem") chambers.Add(input.Count);
                        }
                        input.Add(new CodeInstruction(opcodes[instruction.OpCode.Name], operand));
                    }
                    Check(targets.Count == (actor ? 2 : 1), methodName + " native target count");
                    if (!actor) Check(chambers.Count == 1, "room native Chamber anchor remains distinct");
                    object[] before = input.Select(instruction => instruction.operand).ToArray();
                    System.Reflection.Emit.OpCode[] beforeOpcodes = input.Select(instruction => instruction.opcode).ToArray();
                    MethodInfo model = AccessTools.Method(actor ? typeof(AIActor) : typeof(RoomHandler), methodName);
                    List<CodeInstruction> output = new List<CodeInstruction>(WorldRewardPassiveTranspiler(input, model));
                    Check(output.Count == input.Count && Enumerable.Range(0, input.Count).All(index => output[index].opcode == beforeOpcodes[index]
                        && (targets.Contains(index) ? Equals(output[index].operand, replacement) : Equals(output[index].operand, before[index]))),
                        methodName + " product transpiler changes only target operands");
                    if (!actor) Check(chambers.All(index => Equals(output[index].operand, getter)), "room transpiler preserves Chamber call");
                }
            }
        }
        public static int Main(string[] args)
        {
            bool completed = false;
            try
            {
                InspectNativeIl(args[0]);
                if (args[1] != "without-consumers")
                {
                    Harmony harmony = new Harmony("etgm.reward.passive.consumers");
                    foreach (Type model in new[] { typeof(RoomHandler), typeof(AIActor) })
                        harmony.Patch(AccessTools.Method(model, model == typeof(AIActor) ? "HandleLootPinata" : "HandleRoomClearReward"),
                            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "WorldRewardPassiveTranspiler"));
                }
                RoomCases(); CoinCases(); RoleCases(); completed = true;
            }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + error); }
            Console.WriteLine("REWARD-PASSIVE-CONSUMERS checks=" + checks + " failures=" + failures + " errors=" + errors + " completed=" + (completed ? 1 : 0));
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
