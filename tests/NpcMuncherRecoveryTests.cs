using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null)) return;
            GameObject gameObject = value as GameObject;
            if (gameObject != null && gameObject.gun != null) gameObject.gun.destroyed = true;
            value.destroyed = true;
        }
        public static bool operator ==(Object first, Object second)
        {
            bool firstNull = ReferenceEquals(first, null) || first.destroyed;
            bool secondNull = ReferenceEquals(second, null) || second.destroyed;
            return firstNull || secondNull ? firstNull == secondNull : ReferenceEquals(first, second);
        }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
        public int GetInstanceID() { return GetHashCode(); }
    }
    public class GameObject : Object
    {
        public Gun gun;
        public readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public GameObject() { }
        public GameObject(string name) { }
        public T GetComponent<T>() where T : class
        {
            object value;
            return components.TryGetValue(typeof(T), out value) ? value as T : gun as T;
        }
    }
    public class Transform
    {
        public Vector3 position;
        public Transform parent;
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class Component : Object
    {
        public Transform transform = new Transform();
        public GameObject gameObject = new GameObject();
        public tk2dBaseSprite sprite = new tk2dBaseSprite();
        public TalkDoerLite talkDoer;
        public FixtureAnimator aiAnimator = new FixtureAnimator(), spriteAnimator = new FixtureAnimator();
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public Vector2 XY() { return this; }
        public static Vector3 Lerp(Vector3 first, Vector3 second, float fraction) { return second; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 down { get { return new Vector2(0f, -1f); } }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator *(float factor, Vector2 value) { return new Vector2(factor * value.x, factor * value.y); }
        public Vector3 ToVector3ZUp() { return this; }
    }
    public struct Bounds { public Vector3 center; }
    public class WaitForSeconds { public float seconds; public WaitForSeconds(float value) { seconds = value; } }
    public static class Time { public static float unscaledTime; }
    public static class Random { public static float value = 0.5f; }
    public static class Application { public static bool isPlaying; }
    public class AnimationCurve { public float Evaluate(float value) { return value; } }
    public static class Mathf
    {
        public static int Min(int first, int second) { return Math.Min(first, second); }
        public static int Max(int first, int second) { return Math.Max(first, second); }
        public static float SmoothStep(float start, float end, float amount) { return end; }
    }
    public static class Debug
    {
        public static void Log(string message) { }
        public static void LogError(string message) { Console.WriteLine("NATIVE_LOG " + message); }
    }
}

public class FixtureCoroutine
{
    public IEnumerator routine;
    public bool complete;
    public FixtureCoroutine waiting;
    public void Step()
    {
        if (complete || waiting != null && !waiting.complete) return;
        complete = !routine.MoveNext();
        waiting = complete ? null : routine.Current as FixtureCoroutine;
    }
}
public static class FixtureScheduler
{
    private static readonly List<FixtureCoroutine> routines = new List<FixtureCoroutine>();
    public static FixtureCoroutine Start(IEnumerator routine)
    {
        FixtureCoroutine coroutine = new FixtureCoroutine { routine = routine };
        routines.Add(coroutine);
        coroutine.Step();
        return coroutine;
    }
    public static void Drain()
    {
        for (int frame = 0; frame < 100 && routines.Count != 0; frame++)
        {
            foreach (FixtureCoroutine routine in new List<FixtureCoroutine>(routines)) routine.Step();
            routines.RemoveAll(delegate(FixtureCoroutine routine) { return routine.complete; });
        }
        if (routines.Count != 0) throw new InvalidOperationException("Fixture scheduler exceeded 100 steps.");
    }
    public static void Reset() { routines.Clear(); }
}
public static class BraveTime { public static float DeltaTime = 1f; }
public class FixtureAnimator
{
    public int CurrentFrame;
    public void PlayUntilFinished(string name) { }
    public void PlayUntilCancelled(string name) { }
}
public class tk2dBaseSprite : UnityEngine.Object
{
    public enum Anchor { MiddleCenter }
    public Vector2 WorldCenter;
    public object Collection;
    public int spriteId;
    public float HeightOffGround;
    public Bounds GetBounds() { return new Bounds(); }
    public static T AddComponent<T>(GameObject owner, object collection, int id) where T : tk2dBaseSprite, new() { return new T(); }
    public void PlaceAtPositionByAnchor(Vector3 position, Anchor anchor) { }
    public void UpdateZDepth() { }
}
public class tk2dSprite : tk2dBaseSprite { }
public class PickupObject : Component
{
    public enum ItemQuality { COMMON, D, C, B, A, S }
    public int PickupObjectId;
    public ItemQuality quality = ItemQuality.C;
    public virtual bool CanActuallyBeDropped(PlayerController player) { return true; }
    public bool PrerequisitesMet() { return true; }
}
public class Gun : PickupObject
{
    public bool InfiniteAmmo;
    public int ammo = 37;
    public string gunName = "fixture";
    public Gun(int id) { PickupObjectId = id; gameObject.gun = this; }
    public tk2dBaseSprite GetSprite() { return sprite; }
    public void OnEnable() { }
}
public class MetronomeItem : PickupObject
{
    public void MidGameSerialize(List<object> values) { throw new NotSupportedException("Metronome is outside the gun-trade fixture."); }
    public void MidGameDeserialize(List<object> values) { throw new NotSupportedException("Metronome is outside the gun-trade fixture."); }
}
public class PlayerController : UnityEngine.Object
{
    public GunInventory inventory;
    public Stats stats = new Stats();
    public Vector3 CenterPosition;
    public Gun CurrentGun { get { return inventory.CurrentGun; } }
    public PlayerController() { inventory = new GunInventory { m_owner = this }; }
}
public class Stats { public void RecalculateStats(PlayerController player) { } }
public class Overrides { public void ClearOverrides() { } }
public partial class GunInventory
{
    public List<Gun> m_guns = new List<Gun>();
    public List<float> m_perGunDrainData = new List<float>();
    public Dictionary<Gun, float> m_gunStowedTime = new Dictionary<Gun, float>();
    public Gun m_currentGun, m_currentSecondaryGun;
    public PlayerController m_owner;
    public Overrides m_dualWielding = new Overrides();
    public bool DualWielding;
    public Gun CurrentGun { get { return m_currentGun; } }
    public Gun CurrentSecondaryGun { get { return m_currentSecondaryGun; } }
    public List<Gun> AllGuns { get { return m_guns; } }
    public void Add(Gun gun)
    {
        m_guns.Add(gun); m_perGunDrainData.Add(0f); m_gunStowedTime[gun] = 0f; m_currentGun = gun;
    }
    public void ChangeGun(int amount, bool newGun = false, bool overrideGunLock = false)
    {
        if (m_guns.Count > 1)
            m_currentGun = m_guns[(m_guns.IndexOf(m_currentGun) + m_guns.Count + amount) % m_guns.Count];
    }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public object Dungeon = new object();
    public bool IsLoadingLevel;
    public HashSet<string> ExtantShopTrackableGuids = new HashSet<string>();
}
public class PickupObjectDatabase
{
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
    public readonly Dictionary<int, PickupObject> objects = new Dictionary<int, PickupObject>();
    public PickupObject InternalGetById(int id) { PickupObject pickup; return objects.TryGetValue(id, out pickup) ? pickup : null; }
    public static PickupObject GetById(int id) { return Instance.InternalGetById(id); }
}
public enum TrackedStats { GUNBERS_MUNCHED, GUNBERS_EVIL_MUNCHED }
public enum GungeonFlags { NONE, MUNCHER_EVIL_COMPLETE, RECIPE_ONE, RECIPE_TWO }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public int munched, evil;
    public readonly HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();
    public void RegisterStatChange(TrackedStats stat, float amount)
    { if (stat == TrackedStats.GUNBERS_MUNCHED) munched += (int)amount; else evil += (int)amount; }
    public void SetFlag(GungeonFlags flag, bool value) { if (value) flags.Add(flag); else flags.Remove(flag); }
    public bool GetFlag(GungeonFlags flag) { return flags.Contains(flag); }
    public int QueryEncounterableDifferentiator(EncounterTrackable trackable) { return 0; }
}
public class EncounterTrackable { public string EncounterGuid; }
public class WeightedGameObject { public GameObject gameObject; public float weight = 1f; }
public class GenericLootTable
{
    public readonly List<WeightedGameObject> items = new List<WeightedGameObject>();
    public List<WeightedGameObject> GetCompiledRawItems() { return items; }
}
public class DebrisObject : UnityEngine.Object
{
    public PickupObject pickup;
    public int bounceCount;
    public Action<DebrisObject> OnGrounded;
    public T[] GetComponentsInChildren<T>(bool inactive) where T : class { return new T[] { pickup as T }; }
}
public class PlayMakerFSM { public FixtureFsmVariables FsmVariables = new FixtureFsmVariables(); }
public class FixtureFsmVariables
{
    public FsmBool usable = new FsmBool();
    public FsmBool FindFsmBool(string name) { return usable; }
}
public class FsmBool { public bool Value = true; }
public class GunberMuncherRecipe
{
    public List<int> gunIDs_A = new List<int>();
    public List<int> gunIDs_B = new List<int>();
    public int resultID;
    public GungeonFlags flagToSet;
}
public partial class GunberMuncherController : Component
{
    public int RequiredNumberOfGuns = 2, m_gunsTossed, evilMuncherReward = 599;
    public bool IsProcessing, CanBeReused = true;
    public bool ShouldGiveReward { get; set; }
    public float evilMuncherPostRewardChance;
    public readonly List<GunberMuncherRecipe> DefinedRecipes = new List<GunberMuncherRecipe>();
    public GenericLootTable LootTable = new GenericLootTable();
    public AnimationCurve QualityDistribution = new AnimationCurve();
    public Gun m_first, m_second;
    public FixtureCoroutine StartCoroutine(IEnumerator routine) { return FixtureScheduler.Start(routine); }
    private void DoSteamOnGrounded(DebrisObject debris) { }
}
public class WitchCauldronController : Component
{
    public bool IsGunInPot;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool TossPlayerEquippedGun(PlayerController player) { throw new NotSupportedException("Witch is outside #1004."); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator DelayedItemSpawn(GameObject item, float delay)
    {
        yield return new WaitForSeconds(delay);
        LootEngine.SpawnItem(item, transform.position, Vector2.down, 2f);
    }
}
public static class LootEngine
{
    public static readonly List<DebrisObject> spawned = new List<DebrisObject>();
    public static readonly List<GameObject> requested = new List<GameObject>();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static DebrisObject SpawnItem(GameObject item, Vector3 position, Vector2 direction, float force,
        bool invalid = true, bool poof = false, bool disableHeightBoost = false)
    {
        requested.Add(item);
        Gun clone = new Gun(item.GetComponent<Gun>().PickupObjectId);
        clone.transform.position = position;
        return SpawnInternal(clone.gameObject, position, direction, force, invalid, poof, false, disableHeightBoost);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static DebrisObject SpawnInternal(GameObject item, Vector3 position, Vector2 direction, float force,
        bool invalid, bool poof, bool disablePostprocessing, bool disableHeightBoost)
    {
        DebrisObject debris = new DebrisObject { pickup = item.GetComponent<PickupObject>() };
        spawned.Add(debris);
        return debris;
    }
}
public class TalkDoerLite : Component { public PlayerController TalkingPlayer; public bool IsInteractable = true; }
public class GameUIRoot { public static object Instance = new object(); }
namespace HutongGames.PlayMaker
{
    public class FsmEvent { public string Name; public FsmEvent(string name) { Name = name; } }
    public class FsmState { }
    public class Fsm
    {
        public bool Active = true;
        public FsmState ActiveState = new FsmState();
        public readonly List<FsmEvent> events = new List<FsmEvent>();
        public void Event(FsmEvent value) { events.Add(value); }
    }
    public class FsmStateAction
    {
        public Fsm Fsm = new Fsm();
        public GameObject Owner;
        public virtual void OnEnter() { }
        public virtual void OnUpdate() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public virtual void OnExit() { }
        public void Finish() { }
    }
}
namespace HutongGames.PlayMaker.Actions
{
    public partial class MunchCurrentGun : FsmStateAction
    {
        public FsmEvent rewardGivenEvent = new FsmEvent("reward"), noRewardEvent = new FsmEvent("no-reward");
        private GunberMuncherController m_muncher;
    }
    public partial class TossCurrentGunInPot : FsmStateAction
    {
        public FsmEvent SuccessEvent = new FsmEvent("success");
        private WitchCauldronController m_cauldron;
    }
}

namespace EtgMultiplayer
{
    internal sealed class CompatPickupWireMap
    {
        internal const int FirstExternal = 824;
        internal const byte GroundExternalIdFlag = 0x80, GroundExternalGunLinkFlag = 0x40;
        internal int ToWirePickupId(int id, bool gun = false) { throw new NotSupportedException("Ground pickup mapping is outside this fixture."); }
        internal int FromWirePickupId(int id, bool gun = false) { throw new NotSupportedException("Ground pickup mapping is outside this fixture."); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const int NpcJailKeyId = 392;
        private sealed class RecoveryPickupRefs
        {
            public int WriteId(int id, byte kind = 0) { throw new NotSupportedException("External pickup remapping is outside this fixture."); }
            public int ReadId(int id, byte kind = 0) { throw new NotSupportedException("External pickup remapping is outside this fixture."); }
        }
        private static byte[] EncodeRecoveryPickupState(PickupState state, RecoveryPickupRefs refs)
        {
            if (refs != null) throw new NotSupportedException("Recovery pickup remapping is outside this fixture.");
            return EncodePickupState(state);
        }
        private static PickupState DecodeRecoveryPickupState(byte[] bytes, RecoveryPickupRefs refs)
        {
            if (refs != null) throw new NotSupportedException("Recovery pickup remapping is outside this fixture.");
            return DecodePickupState(bytes, 0, bytes.Length);
        }
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient = true, recoveryRuntimeEnabled = true;
        private uint sessionEpoch = 9;
        private int myFloor = 2, hostFloorCounter = 2;
        private Guid participantId = new Guid("10000000-0000-0000-0000-000000000001");
        private Guid incomeBranchAuthority = new Guid("20000000-0000-0000-0000-000000000001");
        private object currentFloorDescriptor = new object();
        private PlayerController primary;
        private int npcTradeGeneration, npcHostJournalGeneration;
        private bool npcHostJournalDirty, npcTradeHostInventoryMismatch;
        private float npcHostJournalRetry;
        private readonly HashSet<Guid> npcTradeRecoveredClaims = new HashSet<Guid>();
        private readonly HashSet<NpcGunPayment> npcTradeNativePayments = new HashSet<NpcGunPayment>();
        private List<NpcTrade> npcTrades = new List<NpcTrade>();
        private readonly Dictionary<NpcGunAction, NpcTradeAction> npcTradeActions = new Dictionary<NpcGunAction, NpcTradeAction>();
        private NpcTradeAction npcTradeResume;
        private readonly Dictionary<Component, Guid> services = new Dictionary<Component, Guid>();
        private readonly List<string> errors = new List<string>();
        private byte[] savedTrades, savedContributions, savedInventory;
        private static int checks, failures, infrastructure;
        private static string currentCase;
        private static readonly Dictionary<Gun, int> removalCounts = new Dictionary<Gun, int>();
        private static int tossCalls, rewardCalls, recipeCalls;
        private static readonly FieldInfo NpcMuncherGunsTossed = AccessTools.Field(typeof(GunberMuncherController), "m_gunsTossed");

        private sealed class RecoveryInventory { public readonly List<RecoveryEquipment> guns = new List<RecoveryEquipment>(); }
        private sealed class ClientRecoveryJournal
        {
            public Guid identity;
            public uint epoch;
            public int floor;
            public RecoveryInventory inventory;
            public List<NpcContribution> npcContributions;
        }
        private sealed class NpcRewardDelivery { public NpcRewardOrigin origin; public DebrisObject grounded; }
        private sealed class Scenario
        {
            public PlayerController player;
            public GunberMuncherController machine;
            public NpcTrade trade;
            public Gun firstOriginal, second, decoy;
            public Guid firstPayment;
            public int firstId, secondId, expected;
        }

        private bool CanUseLocalNpc(PlayerController player) { return sessionStarted && player != null && ReferenceEquals(player, primary); }
        private void ReportNpcInteractionError(Exception error) { errors.Add(error.Message); Console.WriteLine("PRODUCT_ERROR " + error.Message); }
        private void LogBoth(string message) { }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static void RequireRecovery(bool value, string reason) { if (!value) throw new InvalidDataException(reason); }
        private Guid CurrentBranchId() { return incomeBranchAuthority; }
        private Guid ParticipantForSlot(int slot) { return new Guid("40000000-0000-0000-0000-000000000001"); }
        private bool NpcTradeStorageReady() { return recoveryRuntimeEnabled && currentFloorDescriptor != null; }
        private bool EnsureNpcHostTransactions() { throw new NotSupportedException("Host storage is outside this client fixture."); }
        private NpcTrade ProcessNpcTradeCommand(NpcTrade request, NpcTradeCommand command, Guid payment, Guid participant, int slot)
        { throw new NotSupportedException("Host command execution is outside this client fixture."); }
        private Guid NpcServiceIdentity(Component service, out byte kind, out bool reusable)
        {
            GunberMuncherController machine = service as GunberMuncherController;
            kind = machine == null ? (byte)3 : (byte)(machine.RequiredNumberOfGuns == 2 ? 1 : 2);
            reusable = machine != null && machine.CanBeReused;
            Guid identity;
            return service != null && services.TryGetValue(service, out identity) ? identity : Guid.Empty;
        }
        private Component ResolveNpcService(NpcTrade trade)
        {
            foreach (KeyValuePair<Component, Guid> pair in services)
                if (pair.Value == trade.service) return pair.Key;
            return null;
        }
        private void QueueNpcTradeRequest(NpcTrade request, NpcTradeCommand command, Guid payment)
        {
            if (command != NpcTradeCommand.Reserve) throw new NotSupportedException("Only reservation replies are supplied by this fixture.");
            NpcTrade authority = NpcTradeCodec.Copy(request);
            authority.Payment(payment).authorized = true;
            foreach (NpcTradeAction pending in npcTradeActions.Values)
                if (pending.operation == request.id && pending.payment == payment) SetNpcTradeAdmission(pending, authority);
        }
        private static RecoveryEquipment CaptureRecoveryEquipment(PickupObject pickup)
        {
            Gun gun = (Gun)pickup;
            return new RecoveryEquipment { state = new PickupState { pickupId = gun.PickupObjectId, kind = 1, flags = 1, ammo = gun.ammo } };
        }
        private byte[] TryMapNpcTradeEquipment(byte[] bytes, bool writing)
        {
            RecoveryEquipment equipment = DecodeNpcTradeEquipment(bytes);
            int id = equipment.state.pickupId;
            if (id >= CompatPickupWireMap.FirstExternal || equipment.mergedGuns.Count != 0)
                throw new NotSupportedException("External or merged gun mapping is outside this fixture.");
            RequireRecovery(PickupObjectDatabase.GetById(id) is Gun, "Fixture gun is not installed.");
            return bytes;
        }
        private bool PersistLocalNpcTrades() { return PersistNpcContributionState(); }
        private bool PersistNpcContributionState()
        {
            RecoveryInventory inventory = new RecoveryInventory();
            foreach (Gun gun in primary.inventory.AllGuns) inventory.guns.Add(CaptureRecoveryEquipment(gun));
            List<NpcContribution> records = CaptureNpcContributions(inventory);
            byte[] trades = NpcTradeCodec.Encode(npcTrades);
            using (MemoryStream contributionStream = new MemoryStream())
            using (MemoryStream inventoryStream = new MemoryStream())
            {
                WriteNpcContributions(new BinaryWriter(contributionStream), records);
                WriteRecoveryEquipment(new BinaryWriter(inventoryStream), inventory.guns, 1);
                savedTrades = trades;
                savedContributions = contributionStream.ToArray();
                savedInventory = inventoryStream.ToArray();
            }
            return true;
        }

        private static void Check(bool value, string name)
        {
            checks++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + currentCase + ": " + name);
            if (!value) failures++;
        }
        private static void Case(string name, Action action)
        {
            currentCase = name;
            try { action(); }
            catch (Exception error) { infrastructure++; Console.WriteLine("INFRA " + name + ": " + error); }
        }
        public static void CountNativeToss() { tossCalls++; }
        public static void CountNativeRecipe() { recipeCalls++; }
        public static void CountNativeReward() { rewardCalls++; }
        public static void CountNativeRemoval(GunInventory __instance, Gun __0)
        {
            if (__instance.AllGuns.Contains(__0)) return;
            int count; removalCounts.TryGetValue(__0, out count); removalCounts[__0] = count + 1;
        }
        private static int Removed(Gun gun) { int count; return removalCounts.TryGetValue(gun, out count) ? count : 0; }
        private static EtgMultiplayerPlugin NewPlugin()
        {
            Instance = new EtgMultiplayerPlugin { npcGunPaymentReady = true, npcGunActionsReady = true,
                npcMuncherCyclesReady = true, npcContributionHooksReady = true, npcRewardOriginReady = true };
            return Instance;
        }
        private static GunberMuncherController Machine(Guid service)
        {
            GunberMuncherController machine = new GunberMuncherController();
            machine.talkDoer = new TalkDoerLite { gameObject = machine.gameObject };
            machine.gameObject.components[typeof(TalkDoerLite)] = machine.talkDoer;
            machine.gameObject.components[typeof(GunberMuncherController)] = machine;
            machine.gameObject.components[typeof(PlayMakerFSM)] = new PlayMakerFSM();
            machine.DefinedRecipes.Add(new GunberMuncherRecipe { gunIDs_A = new List<int> { 101 },
                gunIDs_B = new List<int> { 202 }, resultID = 501, flagToSet = GungeonFlags.RECIPE_ONE });
            machine.DefinedRecipes.Add(new GunberMuncherRecipe { gunIDs_A = new List<int> { 103 },
                gunIDs_B = new List<int> { 202 }, resultID = 502, flagToSet = GungeonFlags.RECIPE_TWO });
            machine.LootTable.items.Add(new WeightedGameObject { gameObject = PickupObjectDatabase.GetById(599).gameObject });
            Instance.services.Add(machine, service);
            return machine;
        }
        private static MunchCurrentGun Admit(Scenario scenario)
        {
            scenario.machine.talkDoer.TalkingPlayer = scenario.player;
            MunchCurrentGun action = new MunchCurrentGun { Owner = scenario.machine.gameObject };
            action.OnEnter();
            NpcTradeAction pending = Instance.npcTradeActions[Instance.npcGunActions[action]];
            if (pending.operation != Guid.Empty) scenario.trade = NpcTradeCodec.Find(Instance.npcTrades, pending.operation);
            return action;
        }
        private static void FinishAction(MunchCurrentGun action)
        {
            FixtureScheduler.Drain();
            action.OnUpdate();
            action.OnExit();
        }
        private static void AcknowledgePayments(NpcTrade trade)
        {
            foreach (NpcTradePayment payment in trade.payments)
            {
                if (payment.local == NpcTradeLocalPayment.Paid) NpcTradeCodec.MarkPayment(trade, payment.id, NpcTradePaymentStage.Paid);
                if (payment.local == NpcTradeLocalPayment.Cancelled) NpcTradeCodec.MarkPayment(trade, payment.id, NpcTradePaymentStage.Cancelled);
            }
            Instance.PersistNpcContributionState();
        }
        private static Scenario Fresh(int firstId, int secondId, int expected)
        {
            FixtureScheduler.Reset(); removalCounts.Clear();
            tossCalls = rewardCalls = recipeCalls = 0;
            LootEngine.spawned.Clear(); LootEngine.requested.Clear();
            GameStatsManager.Instance = new GameStatsManager();
            PickupObjectDatabase.Instance = new PickupObjectDatabase();
            foreach (int id in new[] { 101, 103, 202, 501, 502, 599, 777, 900 })
                PickupObjectDatabase.Instance.objects.Add(id, new Gun(id));
            GameManager.Instance = new GameManager(); GameUIRoot.Instance = new object(); Time.unscaledTime = 0f;
            npcGunPayment = null; npcGunActionCall = null;
            EtgMultiplayerPlugin plugin = NewPlugin();
            Scenario scenario = new Scenario { player = new PlayerController(), firstId = firstId, secondId = secondId,
                expected = expected, firstOriginal = new Gun(firstId), second = new Gun(secondId), decoy = new Gun(secondId) };
            scenario.player.inventory.Add(new Gun(900)); scenario.player.inventory.Add(scenario.decoy);
            scenario.player.inventory.Add(scenario.second); scenario.player.inventory.Add(scenario.firstOriginal);
            plugin.primary = GameManager.Instance.PrimaryPlayer = scenario.player;
            scenario.machine = Machine(Guid.NewGuid());
            return scenario;
        }
        private static Scenario FirstPaid(int firstId, int secondId, int expected)
        {
            Scenario scenario = Fresh(firstId, secondId, expected);
            MunchCurrentGun action = Admit(scenario);
            Instance.TickNpcTradeActions(); FinishAction(action);
            if (Instance.npcContributions.Count != 1 || scenario.trade == null)
                throw new InvalidOperationException("First-payment fixture did not reach its real product contribution.");
            scenario.firstPayment = scenario.trade.payments[0].id;
            AcknowledgePayments(scenario.trade);
            Check(Removed(scenario.firstOriginal) == 1 && scenario.firstOriginal.destroyed && tossCalls == 1
                && Removed(scenario.second) == 0 && LootEngine.spawned.Count == 0, "first gun paid by native toss/removal without any reward");
            Check(ReferenceEquals(scenario.machine.m_first, PickupObjectDatabase.GetById(firstId))
                && !ReferenceEquals(scenario.machine.m_first, scenario.firstOriginal), "native first slot is database prefab, not destroyed inventory instance");
            Check(scenario.trade.Payment(scenario.firstPayment).stage == NpcTradePaymentStage.Paid
                && scenario.trade.Payment(scenario.firstPayment).local == NpcTradeLocalPayment.Paid
                && Instance.npcContributions[0].debit == NpcDebitEvidence.Removed
                && Instance.npcContributions[0].operation == Guid.Empty, "actual first Paid/localPaid/Removed has EMPTY operation before native reward factory");
            return scenario;
        }
        private static PlayerController RestorePlayer(byte[] bytes)
        {
            List<RecoveryEquipment> inventory = new List<RecoveryEquipment>();
            using (MemoryStream stream = new MemoryStream(bytes)) ReadRecoveryEquipment(new BinaryReader(stream), inventory, 1, 128);
            PlayerController player = new PlayerController();
            foreach (RecoveryEquipment item in inventory) player.inventory.Add(new Gun(item.state.pickupId) { ammo = item.state.ammo });
            Instance.primary = GameManager.Instance.PrimaryPlayer = player;
            return player;
        }
        private static void Restart(Scenario scenario, bool keepSlot)
        {
            byte[] trades = Instance.savedTrades, contributions = Instance.savedContributions, inventory = Instance.savedInventory;
            Guid service = scenario.trade.service, operation = scenario.trade.id;
            EtgMultiplayerPlugin plugin = NewPlugin();
            GameManager.Instance.Dungeon = new object(); GameUIRoot.Instance = new object();
            scenario.player = RestorePlayer(inventory);
            scenario.second = scenario.player.CurrentGun; scenario.decoy = scenario.player.inventory.AllGuns[1];
            List<NpcContribution> decoded;
            using (MemoryStream stream = new MemoryStream(contributions)) decoded = ReadNpcContributions(new BinaryReader(stream));
            List<NpcContribution> prepared = PrepareNpcContributionRecords(decoded);
            PreparedNpcTradeRestore preparedTrades = plugin.PrepareLocalNpcTrades(trades);
            Check(plugin.npcContributions.Count == 0 && plugin.npcTrades.Count == 0, "prepare restore does not publish partial state");
            plugin.InstallNpcContributionRecords(prepared); plugin.InstallLocalNpcTrades(preparedTrades);
            scenario.trade = NpcTradeCodec.Find(plugin.npcTrades, operation);
            if (keepSlot) plugin.services.Add(scenario.machine, service);
            else scenario.machine = Machine(service);
            Check(plugin.npcContributions.Count == 1 && plugin.npcContributions[0].payment == null
                && plugin.npcContributions[0].operation == Guid.Empty && plugin.npcContributions[0].reward == null
                && plugin.npcContributionRoutines.Count == 0, "real codec/prepare/install preserve empty operation and remove runtime references");
            Check(scenario.trade.Payment(scenario.firstPayment).stage == NpcTradePaymentStage.Paid
                && scenario.player.inventory.AllGuns.Count == 3 && Removed(scenario.firstOriginal) == 1,
                "serialized ledger/inventory restore retains first debit without recreating its original gun");
        }
        private static bool ProbeAuthorization(MunchCurrentGun action)
        {
            NpcTradeAction pending = Instance.npcTradeActions[Instance.npcGunActions[action]];
            bool previous = pending.nativeStarted;
            pending.nativeStarted = true;
            bool allowed = false;
            Instance.AuthorizeNpcActionDebit(pending.action, ref allowed);
            pending.nativeStarted = previous;
            return allowed;
        }
        private static void CompleteRecipe(Scenario scenario, bool probeTwice)
        {
            MunchCurrentGun action = Admit(scenario);
            NpcTradeAction pending = Instance.npcTradeActions[Instance.npcGunActions[action]];
            Guid secondPayment = pending.payment;
            if (probeTwice)
            {
                bool allowed = ProbeAuthorization(action);
                NpcGunPayment association = Instance.npcContributions[0].payment;
                Check(allowed && association != null && NpcGunPaymentCurrent(association)
                    && association.gun == null && association.removed && !association.debitEntered,
                    "real Authorize reconstructs current association without an invented original gun/debit");
                Check(ReferenceEquals(scenario.machine.m_first, PickupObjectDatabase.GetById(scenario.firstId))
                    && Removed(scenario.second) == 0 && tossCalls == 1, "authorization restores only database slot before second native debit");
                Check(ProbeAuthorization(action) && ReferenceEquals(association, Instance.npcContributions[0].payment)
                    && tossCalls == 1, "repeated authorization reuses association without replaying first native toss");
            }
            Check(Instance.npcContributions[0].operation == Guid.Empty, "first operation remains empty immediately before native second debit");
            Instance.TickNpcTradeActions();
            NpcMuncherActionDebit(scenario.machine, scenario.player, action);
            Check(Instance.npcContributions[0].operation == Guid.Empty && rewardCalls == 0,
                "second payment has not fabricated any reward binding before native animation reaches factory");
            FinishAction(action); AcknowledgePayments(scenario.trade);
            Check(Removed(scenario.firstOriginal) == 1 && Removed(scenario.second) == 1 && Removed(scenario.decoy) == 0
                && scenario.player.inventory.AllGuns.Count == 2 && scenario.player.inventory.AllGuns.Contains(scenario.decoy)
                && tossCalls == 2, "two actual native tosses total; second exact instance removed once, same-ID spare retained");
            Check(rewardCalls == 1 && recipeCalls == 1 && LootEngine.spawned.Count == 1
                && LootEngine.spawned[0].pickup.PickupObjectId == scenario.expected
                && ReferenceEquals(LootEngine.requested[0], PickupObjectDatabase.GetById(scenario.expected).gameObject),
                "native DoReward/GetItemForPlayer/GetRecipeItem select fixed recipe, never fallback 599");
            Check(GameStatsManager.Instance.munched == 1 && scenario.machine.m_first == null && scenario.machine.m_second == null,
                "actual DoReward increments native statistic and clears both slots");
            Check(action.Fsm.events.Count == 1 && action.Fsm.events[0] == action.rewardGivenEvent,
                "real action update emits reward event for the confirmed second debit");
            if (LootEngine.spawned.Count != 1 || Instance.npcContributions.Count != 2)
            { Check(false, "two contributions and one native spawn required for result validation"); return; }
            DebrisObject debris = LootEngine.spawned[0];
            NpcRewardOrigin origin;
            if (!Instance.npcRewardOrigins.TryGetValue(debris.pickup, out origin))
            { Check(false, "actual reward-origin hooks must observe the native spawn"); return; }
            NpcContribution first = Instance.npcContributions.Find(delegate(NpcContribution record) { return record.id == scenario.firstPayment; });
            NpcContribution second = Instance.npcContributions.Find(delegate(NpcContribution record) { return record.id == secondPayment; });
            Check(first != null && second != null && first.id != second.id && first.operation == scenario.trade.id
                && second.operation == scenario.trade.id && origin.operation == scenario.trade.id
                && ReferenceEquals(origin.player, scenario.player), "real contribution/routine/reward/operation binding joins both payment IDs to same result operation");
            if (first == null || second == null) return;
            Check(ReferenceEquals(first.reward, debris.pickup) && ReferenceEquals(second.reward, debris.pickup)
                && first.rewardEvidence == NpcRewardEvidence.Returned && second.rewardEvidence == NpcRewardEvidence.Returned
                && first.rewardId == scenario.expected && second.rewardId == scenario.expected && ReferenceEquals(origin.debris, debris),
                "actual spawn return certifies one exact reward object for both contributions");
            NpcRewardDelivery delivery = new NpcRewardDelivery { origin = origin, grounded = debris };
            RecoveryEquipment equipment = Instance.ValidateAuthorizedNpcResult(delivery, scenario.trade);
            Check(equipment != null && equipment.state.pickupId == scenario.expected
                && NpcTradeCodec.Same(EncodeNpcTradeEquipment(equipment), scenario.trade.proposedResult),
                "real ValidateAuthorizedNpcResult accepts returned recipe and actual proposal codec");
            if (equipment != null)
            {
                byte[] result = EncodeNpcTradeEquipment(equipment);
                NpcTradeCodec.CommitResult(scenario.trade, 77, result, scenario.trade.rewardX, scenario.trade.rewardY);
                NpcTradeCodec.CommitResult(scenario.trade, 77, result, scenario.trade.rewardX, scenario.trade.rewardY);
                Check(NpcTradeCodec.Decode(NpcTradeCodec.Encode(Instance.npcTrades))[0].pickupId == 77
                    && LootEngine.spawned.Count == 1, "real ledger result commit/replay preserves one native result without respawning");
            }
            NpcGunPayment associationBefore = first.payment;
            first.payment = null;
            Check(Instance.ValidateAuthorizedNpcResult(delivery, scenario.trade) == null, "real result validator rejects missing first runtime association");
            first.payment = associationBefore;
            Check(Instance.errors.Count == 0, "no swallowed product hook error masks the successful path");
        }
        private static void NoDebit(string name, Action<Scenario> mutate)
        {
            Case(name, delegate {
                Scenario scenario = FirstPaid(101, 202, 501); Restart(scenario, false);
                MunchCurrentGun action = Admit(scenario);
                mutate(scenario);
                Gun firstBefore = scenario.machine.m_first, secondBefore = scenario.machine.m_second;
                Instance.TickNpcTradeActions(); FinishAction(action);
                Check(Removed(scenario.second) == 0 && scenario.player.inventory.AllGuns.Contains(scenario.second)
                    && tossCalls == 1 && LootEngine.spawned.Count == 0 && rewardCalls == 0,
                    "invalid evidence refuses before second native toss/removal/reward");
                Check(ReferenceEquals(scenario.machine.m_first, firstBefore) && ReferenceEquals(scenario.machine.m_second, secondBefore),
                    "refusal preserves pre-existing native slots, including conflicting prefab");
            });
        }
        private static void CancellationCases()
        {
            Case("cancel second authorization then retry", delegate {
                Scenario scenario = FirstPaid(101, 202, 501); Restart(scenario, false);
                MunchCurrentGun cancelled = Admit(scenario);
                ProbeAuthorization(cancelled);
                NpcTradeAction pending = Instance.npcTradeActions[Instance.npcGunActions[cancelled]];
                Guid cancelledId = pending.payment;
                cancelled.OnExit(); AcknowledgePayments(scenario.trade);
                NpcMuncherActionDebit(scenario.machine, scenario.player, cancelled);
                Check(scenario.trade.Payment(cancelledId).stage == NpcTradePaymentStage.Cancelled
                    && Removed(scenario.second) == 0 && tossCalls == 1 && Instance.npcContributions.Count == 1,
                    "real cancellation/old-wrapper replay adds no debit or contribution");
                CompleteRecipe(scenario, true);
                Check(scenario.trade.payments.Count == 3 && Instance.npcContributions.Count == 2,
                    "real retry skips cancelled second ticket and keeps the original paid first contribution");
            });
            Case("cancel first ticket then pay a different first gun", delegate {
                Scenario scenario = Fresh(101, 202, 501);
                MunchCurrentGun cancelled = Admit(scenario);
                NpcTrade cancelledTrade = scenario.trade;
                cancelled.OnExit(); AcknowledgePayments(cancelledTrade);
                Check(cancelledTrade.payments[0].stage == NpcTradePaymentStage.Cancelled
                    && Instance.npcContributions.Count == 0 && tossCalls == 0,
                    "real first cancellation has no Removed contribution");
                scenario.player.inventory.m_currentGun = scenario.second;
                MunchCurrentGun replacement = Admit(scenario);
                Instance.TickNpcTradeActions(); FinishAction(replacement); AcknowledgePayments(scenario.trade);
                Check(Removed(scenario.second) == 1 && Removed(scenario.firstOriginal) == 0
                    && scenario.player.inventory.AllGuns.Contains(scenario.firstOriginal)
                    && ReferenceEquals(scenario.machine.m_first, PickupObjectDatabase.GetById(202))
                    && scenario.machine.m_second == null && rewardCalls == 0 && LootEngine.spawned.Count == 0,
                    "legal retry debits new first gun 202; cancelled 101 is neither restored nor part of a recipe");
                Check(Instance.npcContributions.Count == 1 && Instance.npcContributions[0].operation == Guid.Empty
                    && Instance.npcContributions[0].id != cancelledTrade.payments[0].id,
                    "cancelled ticket supplies no contribution or reward authority");
            });
        }
        private static void NegativeCases()
        {
            NoDebit("missing prior contribution", delegate(Scenario scenario) { Instance.npcContributions.Clear(); });
            NoDebit("uncertain host payment", delegate(Scenario scenario) { scenario.trade.payments[0].stage = NpcTradePaymentStage.Uncertain; });
            NoDebit("uncertain local payment", delegate(Scenario scenario) { scenario.trade.payments[0].local = NpcTradeLocalPayment.Uncertain; });
            NoDebit("unconfirmed contribution", delegate(Scenario scenario) { Instance.npcContributions[0].debit = NpcDebitEvidence.Uncertain; });
            NoDebit("foreign contribution participant", delegate(Scenario scenario) { Instance.npcContributions[0].participant = Guid.NewGuid(); });
            NoDebit("old contribution epoch", delegate(Scenario scenario) { Instance.npcContributions[0].epoch--; });
            NoDebit("old contribution floor", delegate(Scenario scenario) { Instance.npcContributions[0].floor--; });
            NoDebit("already bound contribution", delegate(Scenario scenario) { Instance.npcContributions[0].operation = Guid.NewGuid(); });
            NoDebit("existing observed contribution result", delegate(Scenario scenario) {
                NpcContribution record = Instance.npcContributions[0];
                record.operation = Guid.NewGuid(); record.rewardEvidence = NpcRewardEvidence.Observed;
                record.requestedId = record.rewardId = 501;
            });
            NoDebit("wrong paid equipment", delegate(Scenario scenario) { Instance.npcContributions[0].equipment.state.pickupId = 103; });
            NoDebit("unknown first gun asset", delegate(Scenario scenario) { PickupObjectDatabase.Instance.objects.Remove(101); });
            NoDebit("conflicting first slot retains 777", delegate(Scenario scenario) { scenario.machine.m_first = (Gun)PickupObjectDatabase.GetById(777); });
            NoDebit("occupied second slot retains 202", delegate(Scenario scenario) { scenario.machine.m_second = (Gun)PickupObjectDatabase.GetById(202); });
            NoDebit("native processing", delegate(Scenario scenario) { scenario.machine.IsProcessing = true; });
            NoDebit("native pending reward", delegate(Scenario scenario) { scenario.machine.ShouldGiveReward = true; });
            NoDebit("wrong authority branch", delegate(Scenario scenario) { scenario.trade.branch = Guid.NewGuid(); });
            NoDebit("unapproved second ticket", delegate(Scenario scenario) {
                scenario.trade.payments[1].authorized = false; scenario.trade.payments[1].local = NpcTradeLocalPayment.Waiting;
            });
            NoDebit("second equipment changed", delegate(Scenario scenario) { scenario.second.ammo++; });
            NoDebit("different pending service", delegate(Scenario scenario) {
                GunberMuncherController foreign = Machine(Guid.NewGuid());
                foreach (NpcTradeAction pending in Instance.npcTradeActions.Values) pending.service = foreign;
            });
            Case("prepared restore stays uncertain", delegate {
                Scenario scenario = FirstPaid(101, 202, 501); Restart(scenario, false);
                NpcContribution record = Instance.npcContributions[0]; record.debit = NpcDebitEvidence.Prepared;
                List<NpcContribution> prepared = PrepareNpcContributionRecords(new List<NpcContribution> { record });
                Instance.InstallNpcContributionRecords(prepared);
                MunchCurrentGun action = Admit(scenario); Instance.TickNpcTradeActions(); FinishAction(action);
                Check(prepared[0].debit == NpcDebitEvidence.Uncertain && prepared[0].payment == null
                    && Removed(scenario.second) == 0, "actual Prepare never promotes interrupted intent to confirmed removal");
            });
            Case("foreign restore journal rejects before install", delegate {
                Scenario scenario = FirstPaid(101, 202, 501);
                byte[] journal = Instance.savedTrades; Instance.participantId = Guid.NewGuid();
                bool rejected = false;
                try { Instance.PrepareLocalNpcTrades(journal); } catch (InvalidDataException) { rejected = true; }
                Check(rejected && tossCalls == 1 && Removed(scenario.second) == 0, "real ledger ValidateOwner rejects foreign recipient restore");
            });
            Case("another machine receives its own first gun", delegate {
                Scenario scenario = FirstPaid(101, 202, 501); Restart(scenario, false);
                Guid paidOperation = scenario.trade.id;
                GunberMuncherController original = scenario.machine;
                scenario.machine = Machine(Guid.NewGuid());
                MunchCurrentGun action = Admit(scenario); Instance.TickNpcTradeActions(); FinishAction(action);
                Check(scenario.trade.id != paidOperation && original.m_first == null
                    && ReferenceEquals(scenario.machine.m_first, PickupObjectDatabase.GetById(202))
                    && scenario.machine.m_second == null && Instance.npcContributions[0].payment == null
                    && Removed(scenario.second) == 1 && LootEngine.spawned.Count == 0,
                    "real admission keeps different service separate; new first debit cannot borrow old 101");
            });
        }
        public static int Main()
        {
            try
            {
                Harmony harmony = new Harmony("etgm.tests.npc-muncher-recovery");
                Instance = new EtgMultiplayerPlugin();
                Instance.InstallNpcGunPaymentHooks(harmony);
                Instance.InstallNpcContributionHooks(harmony);
                Instance.InstallNpcRewardOriginHooks(harmony);
                harmony.Patch(AccessTools.Method(typeof(GunInventory), "RemoveGunFromInventory"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CountNativeRemoval"));
                harmony.Patch(AccessTools.Method(typeof(GunberMuncherController), "TossObjectIntoPot"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CountNativeToss"));
                harmony.Patch(AccessTools.Method(typeof(GunberMuncherController), "GetRecipeItem"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CountNativeRecipe"));
                harmony.Patch(AccessTools.Method(typeof(GunberMuncherController), "DoReward"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CountNativeReward"));
            }
            catch (Exception error) { Console.WriteLine("INSTALL_ERROR " + error); return 2; }
            Case("restart fixed recipe 101+202", delegate {
                Scenario scenario = FirstPaid(101, 202, 501); Restart(scenario, false); CompleteRecipe(scenario, true);
            });
            Case("restart different first gun 103+202", delegate {
                Scenario scenario = FirstPaid(103, 202, 502); Restart(scenario, false); CompleteRecipe(scenario, true);
            });
            Case("restart reversed native recipe 202+101", delegate {
                Scenario scenario = FirstPaid(202, 101, 501); Restart(scenario, false); CompleteRecipe(scenario, true);
            });
            Case("uninterrupted original payment references", delegate {
                Scenario scenario = FirstPaid(101, 202, 501);
                Check(NpcGunPaymentCurrent(Instance.npcContributions[0].payment), "original live payment is current");
                CompleteRecipe(scenario, false);
            });
            Case("restored journal with same native first slot", delegate {
                Scenario scenario = FirstPaid(101, 202, 501); Restart(scenario, true); CompleteRecipe(scenario, true);
            });
            CancellationCases();
            NegativeCases();
            Console.WriteLine("NPC-MUNCHER-RECOVERY checks=" + checks + " failures=" + failures + " infrastructure=" + infrastructure);
            return infrastructure != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
