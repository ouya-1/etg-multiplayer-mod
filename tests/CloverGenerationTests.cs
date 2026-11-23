using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static void Destroy(Object value)
        {
            AccessTools.Method(value.GetType(), "OnDestroy").Invoke(value, null);
            value.destroyed = true;
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public Vector3 ToVector3ZUp() { return new Vector3(x, y); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y;
        public Vector3(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y); }
        public RoomHandler GetAbsoluteRoom() { return DungeonPlaceableUtility.Room; }
    }
    public class Transform { public Vector3 position; public Transform parent; }
    public class Component
    {
        private static int nextInstance;
        private readonly int instance = ++nextInstance;
        public Transform transform = new Transform();
        public int GetInstanceID() { return instance; }
    }
    public class GameObject
    {
        public Chest chest;
        private readonly Transform attachedTransform = new Transform();
        public Transform transform { get { return chest == null ? attachedTransform : chest.transform; } }
        public T GetComponent<T>() where T : class { return chest as T; }
        public T GetComponentInChildren<T>() where T : new() { return new T(); }
    }
    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int Max(int left, int right) { return Math.Max(left, right); }
    }
    public static class Time { public static float unscaledTime; }
    public static class Random
    {
        public static CountingRandom Generator;
        public static float value { get { return (float)Generator.NextDouble(); } }
    }
}
namespace Dungeonator
{
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
        public static IntVector2 Zero { get { return new IntVector2(); } }
    }
    public class RoomArea { public IntVector2 basePosition = new IntVector2(10, 20); }
    public class RoomHandler { public RoomArea area = new RoomArea(); }
    public class Dungeon
    {
        public TileIndices tileIndices = new TileIndices();
        public static Action Reached;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void FloorReached() { if (Reached != null) Reached(); }
    }
}
public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
public static class GlobalDungeonData { public enum ValidTilesets { CASTLEGEON, GUNGEON } }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsSeeded = true;
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
    public bool IsLoadingLevel, IsFoyer;
    public Dungeon BestGenerationDungeonPrefab = new Dungeon();
    public Dungeon Dungeon = new Dungeon();
}
public class OtherPassiveItem { }
public partial class BankBagItem : PassiveItem
{
    public GameObject AttachmentObject = new GameObject();
    private GameObject instanceAttachment;
    private tk2dSprite instanceAttachmentSprite;
    public int DamageCallbacks;
    private void HandlePlayerDamaged(PlayerController player) { DamageCallbacks++; }
}
public partial class PassiveItem : PickupObject
{
    public static readonly Dictionary<PlayerController, Dictionary<Type, int>> ActiveFlagItems = new Dictionary<PlayerController, Dictionary<Type, int>>();
    public static bool LocalFlag
    {
        get { return IsFlagSetForCharacter(GameManager.Instance.PrimaryPlayer, typeof(SevenLeafCloverItem)); }
        set { ActiveFlagItems[GameManager.Instance.PrimaryPlayer] = new Dictionary<Type, int> { { typeof(SevenLeafCloverItem), value ? 1 : 0 } }; }
    }
    public static int OriginalCalls;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsFlagSetAtAll(Type itemType) { OriginalCalls++; return NativeIsFlagSetAtAll(itemType); }
    protected bool m_pickedUp, m_pickedUpThisRun;
    protected PlayerController m_owner;
    public PlayerController Owner { get { return m_owner; } }
    public bool PickedUp { get { return m_pickedUp; } }
    public PlayerController OwnerAtDisable;
    public virtual void Pickup(PlayerController player)
    {
        m_pickedUp = true;
        m_owner = player;
        player.passiveItems.Add(this);
    }
    public virtual DebrisObject Drop(PlayerController player)
    {
        m_pickedUp = false;
        DisableEffect(player);
        m_owner = null;
        return new DebrisObject { item = this };
    }
    protected void DisableEffect(PlayerController player) { OwnerAtDisable = player; }
    private void GetRidOfMinimapIcon() { }
}
public partial class PlayerController : UnityEngine.Object
{
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public DebrisObject CallerDrop(PassiveItem item)
    {
        passiveItems.Remove(item);
        return item.Drop(this);
    }
    public HealthHaver healthHaver = new HealthHaver();
    public object specRigidbody = new object();
    public RoomHandler CurrentRoom = new RoomHandler();
    public Action<PlayerController> OnReceivedDamage;
    public tk2dSprite sprite = new tk2dSprite();
    public PlayerStats stats = new PlayerStats();
    public int AttachmentRegistrations, AttachmentRemovals;
    public GameObject RegisterAttachedObject(GameObject prefab, string anchor)
    {
        AttachmentRegistrations++;
        return new GameObject();
    }
    public void DeregisterAttachedObject(GameObject attachment) { AttachmentRemovals++; }
}
public class tk2dSprite { public Transform transform = new Transform(); }
public static class Minimap { public static bool HasInstance; }
public class PlayerStats
{
    public int Recalculations;
    public void RecalculateStats(PlayerController player) { Recalculations++; }
}
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public int RemovedPassives;
    public void RemovePassiveItemFromDock(PassiveItem item) { RemovedPassives++; }
}
public class HealthHaver { public bool IsDead; }
public class DebrisObject
{
    public PassiveItem item;
    public T GetComponent<T>() where T : class, new() { return item as T ?? new T(); }
}
public enum GungeonFlags { SYNERGRACE_UNLOCKED }
public enum TrackedStats { Value }
public enum TrackedMaximums { Value }
public class EncounterDatabaseEntry { }
public class EncounterTrackable { }
public class PrototypeDungeonRoom { }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool GetFlag(GungeonFlags flag) { return false; }
}
public class PickupObject : UnityEngine.Object
{
    public enum ItemQuality { EXCLUDED = -100, SPECIAL = -50, COMMON = 0, D, C, B, A, S }
    protected virtual void OnDestroy() { }
}
public class Chest : Component
{
    public enum GeneralChestType { WEAPON, ITEM }
    public PickupObject.ItemQuality quality;
    public GameObject gameObject;
    public Chest(PickupObject.ItemQuality selected) { quality = selected; gameObject = new GameObject { chest = this }; }
}
public class FlippableCover : Component { }
public class GenericLootTable { }
public static class StaticReferenceManager
{
    public static int DChestsSpawnedInTotal, DChestsSpawnedOnFloor, ItemChestsSpawnedOnFloor, WeaponChestsSpawnedOnFloor;
    public static List<Chest> AllChests = new List<Chest>();
}
public sealed class CountingRandom : System.Random
{
    public int Calls;
    public CountingRandom(int seed) : base(seed) { }
    public override double NextDouble() { Calls++; return base.NextDouble(); }
}
public static class BraveRandom
{
    public static CountingRandom GeneratorRandom;
    public static float GenerationRandomValue() { return (float)GeneratorRandom.NextDouble(); }
}
public class FloorRewardData
{
    public float GunVersusItemPercentChance = 0.5f;
    public PickupObject.ItemQuality GetRandomTargetQuality(bool isGenerationForMagnificence, bool forceDChanceZero)
    {
        BraveRandom.GenerationRandomValue();
        return PickupObject.ItemQuality.C;
    }
}
public static class DungeonPlaceableUtility
{
    public static RoomHandler Room;
    public static GameObject InstantiateDungeonPlaceable(GameObject prefab, RoomHandler room, IntVector2 position, bool deferConfiguration)
    {
        Room = room;
        Chest copy = new Chest(prefab.chest.quality);
        copy.transform.position = new Vector3(room.area.basePosition.x + position.x, room.area.basePosition.y + position.y);
        return copy.gameObject;
    }
}
public partial class RewardManager
{
    public float GlobalSynerchestChance;
    public Chest Synergy_Chest = new Chest(PickupObject.ItemQuality.B);
    public GenericLootTable ItemsLootTable = new GenericLootTable(), GunsLootTable = new GenericLootTable();
    private FloorRewardData GetRewardDataForFloor(GlobalDungeonData.ValidTilesets tileset) { return new FloorRewardData(); }
    private Chest GetTargetChestPrefab(PickupObject.ItemQuality quality) { return new Chest(quality); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool IsNpcPersonalReward(Component component) { return false; }
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient { get { return HasManualPeer; } }
        private bool HasManualPeer, sessionStarted;
        private uint sessionEpoch = 7;
        private class FloorDescriptor { public int generation = 1, seed = 123; }
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor();
        private readonly Dictionary<string, string> clientGenAuthority = new Dictionary<string, string>();
        private int clientGenAuthorityFloor = -1, genAuthorityMissLogged;
        private uint clientGenAuthorityEpoch;
        private long genAuthorityOverrides, genAuthorityMisses;
        private const int GenAuthorityMissLogCap = 32;
        private bool generationAssemblyOpen;
        private Dungeon generationAssemblyDungeon;
        private Dictionary<string, string> hostAssemblyReads;
        private int hostAssemblyReadsFloor = -1;
        private byte[] hostDungeonLayout;
        private int hostDungeonLayoutFloor = -1, hostDungeonLayoutSeed;
        private uint hostDungeonLayoutEpoch;
        private const string DungeonLayoutKey = "DL:1", GenerationSpiceKey = "P:Spice";
        private byte generationSpiceStage;
        private string hostGenAuthorityEncoded;
        private byte[] hostGenAuthorityBytes, hostGenAuthorityDigest, clientGenAuthBytes, clientGenAuthDigest;
        private int hostGenAuthorityFloor = -1, hostGenAuthorityKeys, hostGenAuthorityCursor;
        private uint hostGenAuthorityEpoch, clientGenAuthEpoch;
        private float hostGenAuthorityNextSend, clientGenAuthFirstChunkAt, clientGenAuthorityWaitStartAt;
        private bool[] clientGenAuthChunks;
        private int clientGenAuthReceived, clientGenAuthFloor, clientGenAuthorityWaitStartFloor;
        private bool clientGenAuthComplete;
        private static bool genDiagOpen;
        private static int genDiagFloor, genDiagCalls;
        private static float genDiagOpenedAt;
        private static uint genDiagSeqHash;
        private static string genDiagFlow, genDiagInputs;
        private static readonly Dictionary<string, string> genDiagSeen = new Dictionary<string, string>();
        private static readonly List<string> genDiagOrder = new List<string>();
        private const int GenDiagMaxDistinct = 600;
        private int localLayoutFloor = -1;
        private uint localLayoutHash;
        private const byte EnvironmentMinor = 1, EnvironmentMajor = 2, EnvironmentObject = 3, EnvironmentChest = 5, EnvironmentTableSpawn = 4;
        private const int EnvironmentFrozenIdCapacity = 8192;
        private class FrozenEnvironmentId { public byte kind; public int id; }
        private readonly Dictionary<int, FrozenEnvironmentId> environmentFrozenIdByInstance = new Dictionary<int, FrozenEnvironmentId>();
        private long environmentFrozenIdHits, environmentFrozenIdOverflows;
        private bool identitiesFrozen;
        private static int checks, failures;
        private void LogBoth(string message) { }
        private void FreezeGeneratedEnvironmentIdentities() { identitiesFrozen = true; }
        private void InstallDungeonLayoutHooks(Harmony harmony) { }
        private int SpiceLootCount(object player, bool includeShared) { return 0; }
        private string DescribeGenerationInputs() { return "fixture"; }
        private static int KickableEnvironmentId(Component component) { return 0; }
        private static int TableId(FlippableCover component) { return 0; }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static EtgMultiplayerPlugin Start(bool client, bool connected)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { HasManualPeer = client, sessionStarted = connected };
            Instance = plugin;
            genDiagOpen = false;
            genDiagSeen.Clear();
            genDiagOrder.Clear();
            plugin.OpenGenerationDiag();
            plugin.hostDungeonLayout = new byte[] { 1, 2, 3 };
            plugin.hostDungeonLayoutFloor = plugin.currentFloorDescriptor.generation;
            plugin.hostDungeonLayoutEpoch = plugin.sessionEpoch;
            plugin.hostDungeonLayoutSeed = plugin.currentFloorDescriptor.seed;
            return plugin;
        }

        private string Publish()
        {
            CaptureHostGenAuthoritySnapshot(currentFloorDescriptor.generation, genDiagSeen, "fixture");
            return hostGenAuthorityEncoded;
        }

        private void Receive(string encoded, int floor, uint epoch)
        {
            DecodeGenAuthoritySnapshot(encoded, clientGenAuthority);
            clientGenAuthorityFloor = floor;
            clientGenAuthorityEpoch = epoch;
        }

        private static string HostSnapshot(bool ownsClover)
        {
            EtgMultiplayerPlugin host = Start(false, true);
            PassiveItem.LocalFlag = ownsClover;
            PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem));
            new Dungeon().FloorReached();
            return host.Publish();
        }

        private static void AuthorityCases()
        {
            foreach (bool hostOwns in new[] { false, true })
            foreach (bool clientOwns in new[] { false, true })
            {
                string snapshot = HostSnapshot(hostOwns);
                EtgMultiplayerPlugin client = Start(true, true);
                client.Receive(snapshot, 1, 7);
                PassiveItem.LocalFlag = clientOwns;
                int originalCalls = PassiveItem.OriginalCalls;
                bool actual = PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem));
                string recorded;
                Check(actual == hostOwns && PassiveItem.OriginalCalls == originalCalls &&
                    genDiagSeen.TryGetValue("P:SevenLeafClover", out recorded) && recorded == (hostOwns ? "1" : "0"),
                    "host-" + hostOwns.ToString().ToLowerInvariant() + "-client-" + clientOwns.ToString().ToLowerInvariant());
            }
            string falseSnapshot = HostSnapshot(false);
            Dictionary<string, string> decoded = new Dictionary<string, string>();
            DecodeGenAuthoritySnapshot(falseSnapshot, decoded);
            Check(decoded.ContainsKey("P:SevenLeafClover") && decoded["P:SevenLeafClover"] == "0", "false-clover-survives-publish-codec");

            foreach (string scope in new[] { "other-type", "offline", "no-instance", "diag-closed", "assembly-closed", "floor-mismatch", "epoch-mismatch", "missing-key" })
            {
                EtgMultiplayerPlugin client = Start(scope != "offline", scope != "offline");
                client.Receive(falseSnapshot, 1, 7);
                Type type = typeof(SevenLeafCloverItem);
                if (scope == "other-type") type = typeof(OtherPassiveItem);
                if (scope == "no-instance") Instance = null;
                if (scope == "diag-closed") genDiagOpen = false;
                if (scope == "assembly-closed") client.generationAssemblyOpen = false;
                if (scope == "floor-mismatch") client.currentFloorDescriptor.generation = 2;
                if (scope == "epoch-mismatch") client.sessionEpoch = 8;
                if (scope == "missing-key") client.clientGenAuthority.Remove("P:SevenLeafClover");
                PassiveItem.LocalFlag = true;
                if (scope == "other-type") PassiveItem.ActiveFlagItems[GameManager.Instance.PrimaryPlayer][type] = 1;
                int before = PassiveItem.OriginalCalls;
                bool actual = PassiveItem.IsFlagSetAtAll(type);
                bool recordExpected = scope == "floor-mismatch" || scope == "epoch-mismatch" || scope == "missing-key";
                Check(actual && PassiveItem.OriginalCalls == before + 1 && genDiagSeen.ContainsKey("P:SevenLeafClover") == recordExpected,
                    "local-result-preserved-" + scope);
            }

            EtgMultiplayerPlugin hostAtCap = Start(false, true);
            for (int index = 0; index < 600; index++) GenDiagRecord("fixture:" + index, "0");
            GenDiagRecord("fixture:overflow", "0");
            Check(genDiagOrder.Count == 600 && !genDiagOrder.Contains("fixture:overflow=0") && genDiagSeen.ContainsKey("fixture:overflow"), "real-diagnostic-cap-reached");
            PassiveItem.LocalFlag = true;
            PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem));
            PassiveItem.LocalFlag = false;
            PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem));
            new Dungeon().FloorReached();
            DecodeGenAuthoritySnapshot(hostAtCap.Publish(), decoded);
            Check(decoded.ContainsKey("P:SevenLeafClover") && decoded["P:SevenLeafClover"] == "0" && genDiagOrder.Count == 600,
                "saturated-diagnostic-still-publishes-clover");

            EtgMultiplayerPlugin host = Start(false, true);
            PassiveItem.LocalFlag = false;
            PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem));
            GenDiagRecord("S:ATTEMPTS", "10");
            Check(host.Publish() == null, "publication-waits-for-freeze");
            bool prefixRanBeforeBody = false;
            Dungeon.Reached = delegate {
                prefixRanBeforeBody = host.identitiesFrozen && !host.generationAssemblyOpen && host.hostAssemblyReads != null;
                PassiveItem.LocalFlag = true;
                PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem));
                GenDiagRecord("S:ATTEMPTS", "11");
            };
            new Dungeon().FloorReached();
            Dungeon.Reached = null;
            genDiagSeen["P:SevenLeafClover"] = "1";
            FreezeGenerationAssemblyReads();
            string frozenSnapshot = host.Publish();
            DecodeGenAuthoritySnapshot(frozenSnapshot, decoded);
            Check(prefixRanBeforeBody && decoded["P:SevenLeafClover"] == "0" && decoded["S:ATTEMPTS"] == "10",
                "freeze-precedes-floorreached-and-copies-once");
            host.currentFloorDescriptor.generation = 2;
            host.hostDungeonLayoutFloor = 2;
            host.OpenGenerationDiag();
            Check(host.hostAssemblyReads == null && !genDiagSeen.ContainsKey("P:SevenLeafClover") && host.Publish() == frozenSnapshot && host.hostGenAuthorityFloor == 1,
                "new-floor-discards-old-assembly-inputs");
            host.ClearGenAuthority();
            Check(host.hostAssemblyReads == null && host.hostGenAuthorityEncoded == null && host.clientGenAuthority.Count == 0 && !host.generationAssemblyOpen,
                "clear-retires-floor-and-session-authority");

            EtgMultiplayerPlugin transition = Start(true, true);
            transition.Receive(falseSnapshot, 1, 7);
            transition.currentFloorDescriptor.generation = 2;
            transition.OpenGenerationDiag();
            PassiveItem.LocalFlag = true;
            Check(PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem)), "next-floor-cannot-use-previous-snapshot");
            transition.Receive(falseSnapshot, 2, 7);
            Check(!PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem)), "next-floor-uses-matching-snapshot");
            transition.sessionEpoch = 8;
            Check(PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem)), "new-epoch-cannot-use-previous-snapshot");
            transition.Receive(falseSnapshot, 2, 8);
            Check(!PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem)), "new-epoch-uses-matching-snapshot");
            new Dungeon().FloorReached();
            Check(PassiveItem.IsFlagSetAtAll(typeof(SevenLeafCloverItem)) && transition.hostAssemblyReads == null,
                "client-freeze-closes-override-without-host-publication");
        }

        private static Chest Generate(bool localFlag, int seed, bool seeded, PickupObject.ItemQuality? forced)
        {
            PassiveItem.LocalFlag = localFlag;
            GameManager.Instance.IsSeeded = seeded;
            BraveRandom.GeneratorRandom = new CountingRandom(seed);
            UnityEngine.Random.Generator = new CountingRandom(seed);
            return new RewardManager().GenerationSpawnRewardChestAt(new IntVector2(4, 6), new RoomHandler(), forced);
        }

        private static void NativeBranchCases()
        {
            Instance = null;
            Chest ordinary = Generate(false, 1, true, null);
            int ordinaryCalls = BraveRandom.GeneratorRandom.Calls;
            Chest clover = Generate(true, 1, true, null);
            int cloverCalls = BraveRandom.GeneratorRandom.Calls;
            Check(cloverCalls == ordinaryCalls + 1 && clover.transform.position.x == ordinary.transform.position.x - 0.5f &&
                (clover.quality == PickupObject.ItemQuality.A || clover.quality == PickupObject.ItemQuality.S), "native-prefix-extra-rng-and-half-cell-offset");
            int hostId = EnvironmentId(EnvironmentChest, clover);
            int clientId = EnvironmentId(EnvironmentChest, ordinary);
            EtgMultiplayerPlugin lookup = Start(true, true);
            StaticReferenceManager.AllChests.Clear();
            StaticReferenceManager.AllChests.Add(ordinary);
            lookup.FreezeEnvironmentId(EnvironmentChest, ordinary);
            Check(hostId != clientId && lookup.FindChestCarrySource(hostId, clover.transform.position) == null,
                "actual-environment-id-and-chest-lookup-reject-divergent-chest");
            Check(lookup.FindChestCarrySource(clientId, clover.transform.position) == null,
                "actual-chest-lookup-also-rejects-half-cell-position");
            ordinary.transform.position = clover.transform.position;
            Check(EnvironmentId(EnvironmentChest, ordinary) == clientId && lookup.FindChestCarrySource(hostId, clover.transform.position) == null,
                "frozen-identity-does-not-repair-late-position-correction");
            Console.WriteLine("NATIVE_PREFIX rng_plain=" + ordinaryCalls + " rng_clover=" + cloverCalls + " delta_x=-0.5 id_equal=" + (hostId == clientId));

            Instance = null;
            Generate(false, 1, false, null);
            int ordinaryGenerationCalls = BraveRandom.GeneratorRandom.Calls;
            int ordinaryUnityCalls = UnityEngine.Random.Generator.Calls;
            Generate(true, 1, false, null);
            Check(BraveRandom.GeneratorRandom.Calls == ordinaryGenerationCalls && UnityEngine.Random.Generator.Calls == ordinaryUnityCalls + 1,
                "native-prefix-unseeded-clover-consumes-unity-rng");
            Console.WriteLine("NATIVE_UNSEEDED generation=" + ordinaryGenerationCalls + "/" + BraveRandom.GeneratorRandom.Calls +
                " unity=" + ordinaryUnityCalls + "/" + UnityEngine.Random.Generator.Calls);

            HashSet<PickupObject.ItemQuality> cloverQualities = new HashSet<PickupObject.ItemQuality>();
            foreach (bool seeded in new[] { true, false })
            foreach (int seed in seeded ? new[] { 1, 3 } : new[] { 1, 2 })
            foreach (bool owns in new[] { true, false })
            {
                EtgMultiplayerPlugin host = Start(false, true);
                Chest hostChest = Generate(owns, seed, seeded, null);
                int hostCalls = BraveRandom.GeneratorRandom.Calls;
                int hostUnityCalls = UnityEngine.Random.Generator.Calls;
                if (owns) cloverQualities.Add(hostChest.quality);
                new Dungeon().FloorReached();
                string encoded = host.Publish();
                EtgMultiplayerPlugin client = Start(true, true);
                client.Receive(encoded, 1, 7);
                Chest clientChest = Generate(!owns, seed, seeded, null);
                int receivedId = EnvironmentId(EnvironmentChest, hostChest);
                StaticReferenceManager.AllChests.Clear();
                StaticReferenceManager.AllChests.Add(clientChest);
                client.FreezeEnvironmentId(EnvironmentChest, clientChest);
                bool matched = hostChest.quality == clientChest.quality && hostCalls == BraveRandom.GeneratorRandom.Calls &&
                    hostUnityCalls == UnityEngine.Random.Generator.Calls &&
                    client.FindChestCarrySource(receivedId, hostChest.transform.position) == clientChest;
                Check(matched, "native-prefix-pair-seeded-" + seeded + "-seed-" + seed + "-host-" + owns);
                Console.WriteLine("PAIR seeded=" + seeded + " seed=" + seed + " host_clover=" + owns + " quality=" + hostChest.quality + "/" + clientChest.quality +
                    " rng=" + hostCalls + "/" + BraveRandom.GeneratorRandom.Calls + " unity=" + hostUnityCalls + "/" + UnityEngine.Random.Generator.Calls +
                    " x=" + hostChest.transform.position.x + "/" + clientChest.transform.position.x);
            }
            Check(cloverQualities.Contains(PickupObject.ItemQuality.A) && cloverQualities.Contains(PickupObject.ItemQuality.S), "native-prefix-covers-red-and-black");
            Instance = null;
            int callsBefore = PassiveItem.OriginalCalls;
            Chest forced = Generate(true, 1, true, PickupObject.ItemQuality.C);
            Check(forced.quality == PickupObject.ItemQuality.C && PassiveItem.OriginalCalls == callsBefore,
                "native-explicit-quality-bypasses-clover-predicate");
        }

        private static void InspectNativeIl(string path)
        {
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path))
            {
                MethodDefinition method = assembly.MainModule.GetType("RewardManager").Methods.Single(candidate => candidate.Name == "GenerationSpawnRewardChestAt");
                var instructions = method.Body.Instructions;
                Instruction flagCall = instructions.Single(instruction => {
                    MethodReference call = instruction.Operand as MethodReference;
                    return call != null && call.DeclaringType.Name == "PassiveItem" && call.Name == "IsFlagSetAtAll";
                });
                Instruction branch = flagCall.Next;
                Instruction end = branch.Operand as Instruction;
                var conditional = instructions.Where(instruction => end != null && instruction.Offset > branch.Offset && instruction.Offset < end.Offset).ToArray();
                Check(flagCall.Previous.Previous.OpCode == OpCodes.Ldtoken && ((TypeReference)flagCall.Previous.Previous.Operand).Name == "SevenLeafCloverItem" &&
                    (branch.OpCode == OpCodes.Brfalse || branch.OpCode == OpCodes.Brfalse_S) &&
                    conditional.Any(instruction => { MethodReference call = instruction.Operand as MethodReference; return call != null && call.Name == "NextDouble"; }),
                    "native-il-clover-predicate-gates-extra-rng");
                Instruction offset = instructions.Single(instruction => instruction.OpCode == OpCodes.Ldc_R4 && (float)instruction.Operand == -0.5f);
                var vectorConstructor = offset.Next.Next.Operand as MethodReference;
                Check(vectorConstructor != null && vectorConstructor.DeclaringType.FullName == "UnityEngine.Vector2" &&
                    instructions.Any(instruction => instruction.Offset > offset.Offset && instruction.Operand is MethodReference && ((MethodReference)instruction.Operand).Name == "set_position"),
                    "native-il-half-cell-offset-precedes-transform-write");
                Console.WriteLine("NATIVE_IL method=" + method.FullName + " predicate_offset=" + flagCall.Offset + " rng_branch_end=" + (end == null ? -1 : end.Offset) + " shift_offset=" + offset.Offset);
            }
        }

        public static int Run(string native, string variant)
        {
            Harmony harmony = new Harmony("etgm.clover974." + variant);
            Start(false, true).InstallGenerationAuthorityHooks(harmony);
            if (variant.StartsWith("reward-", StringComparison.Ordinal)) return RunRewardPassives(harmony, variant);
            if (variant.StartsWith("team-", StringComparison.Ordinal)) return RunTeam(harmony, variant);
            MethodInfo predicate = AccessTools.Method(typeof(PassiveItem), "IsFlagSetAtAll");
            Patches hooks = Harmony.GetPatchInfo(predicate);
            Check(hooks != null && hooks.Prefixes.Any(patch => patch.PatchMethod.Name == "GenAuthOverrideClover") &&
                hooks.Postfixes.Any(patch => patch.PatchMethod.Name == "GenAuthRecordClover"), "actual-installer-attaches-clover-prefix-and-postfix");
            if (variant == "disabled-override") harmony.Unpatch(predicate, HarmonyPatchType.Prefix, harmony.Id);
            AuthorityCases();
            NativeBranchCases();
            InspectNativeIl(native);
            Console.WriteLine("CLOVER974 checks=" + checks + " failures=" + failures + " variant=" + variant);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class CloverEntry
    {
        public static int Main(string[] arguments)
        {
            string core = arguments[0];
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
                string dependency = Path.Combine(core, new AssemblyName(request.Name).Name + ".dll");
                return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
            };
            return EtgMultiplayerPlugin.Run(arguments[1], arguments[2]);
        }
    }
}
