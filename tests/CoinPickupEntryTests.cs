using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace EtgMultiplayer
{
    public class PickupObject
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public bool IsBeingSold;
        public Transform transform = new Transform();
        public int GetInstanceID() { return id; }
    }
    public class RoomHandler { public bool secret; }
    public class Transform { public RoomHandler position; }
    public static class Rooms { public static RoomHandler GetAbsoluteRoom(this RoomHandler room) { return room; } }
    public class Dungeon { public object data = new object(); }
    public class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
    public partial class CurrencyPickup : PickupObject
    {
        public bool IsMetaCurrency, PreventPickup;
        private bool m_hasBeenPickedUp;
        public int nativeCredits;
        public bool Latched { get { return m_hasBeenPickedUp; } }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Pickup(PlayerController player) { nativeCredits++; }
        public void Touch(PlayerController player)
        {
            OnPreCollision(new SpeculativeRigidbody { player = player }, null, null);
        }
    }
    public class SpeculativeRigidbody
    {
        public PlayerController player;
        public T GetComponent<T>() where T : class { return player as T; }
    }
    public class CollisionData { }
    public class HealthHaver { public bool IsDead; }
    public class PlayerController
    {
        public HealthHaver healthHaver = new HealthHaver();
        public bool IsGhost;
    }
    public class GameManager
    {
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
        public bool IsFoyer, IsLoadingLevel;
        public Dungeon Dungeon = new Dungeon();
        public static bool HasInstance { get { return Instance != null; } }
    }
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        private static class ArkController { public static bool IsResettingPlayers { get { return false; } } }
        private sealed class NpcPersonalRewardSource { public Guid owner; public PlayerController player; }
        private static NpcPersonalRewardSource NpcPersonalSource(PickupObject pickup) { return null; }
        private bool CanUseLocalNpc(PlayerController player) { throw new NotSupportedException("Personal NPC pickup is outside the coin fixture."); }
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, applyingPickupGrant, ClientRecoveryBlocked, CheckpointLocalBlocked;
        private bool IsClient = true, pendingStartSeen, localDowned, settlementPending, settlementFinalized;
        private float followLoadTimer = -1;
        private object clientLoadingFloor;
        private int myFloor = 1, hostFloorCounter = 1, mySlot = 1;
        private Guid participantId = Guid.NewGuid();
        private const byte CoinPhaseGrounded = 0;
        private sealed class WorldCoin { public CurrencyPickup pickup; public byte phase; public int floor = 1, personalOwnerSlot = -1; }
        private sealed class Terminals { public bool IsTerminal(uint id) { return false; } }
        private readonly Terminals coinTerminals = new Terminals();
        private readonly Dictionary<int, uint> coinIdByObject = new Dictionary<int, uint>();
        private readonly Dictionary<uint, WorldCoin> worldCoins = new Dictionary<uint, WorldCoin>();
        private readonly HashSet<int> rejectedCoinObjects = new HashSet<int>();
        private sealed class Escrow { public PickupObject pickup; }
        private sealed class PendingDrop { public Escrow escrow; }
        private readonly Dictionary<int, object> pendingLocalDrops = new Dictionary<int, object>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly HashSet<int> retiredPickupObjects = new HashSet<int>();
        private sealed class PickupState { public byte kind; }
        private static PickupState CapturePickupState(PickupObject pickup)
        { return new PickupState { kind = 2 }; }
        private void RegisterPersonalWorldLoot(PickupObject pickup, PickupState state, bool bossReward)
        { personalRegistrations++; netPickupsByObject[pickup.GetInstanceID()] = new NetPickup { state = state }; }
        private bool IsPendingPersonalLoot(PickupObject pickup) { return false; }
        private static bool IsOpenedSecretRoom(RoomHandler room) { return room != null && room.secret; }
        private sealed class NetPickup
        {
            public Guid owner;
            public bool claimed, pendingClaim;
            public PickupState state;
        }
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private int claims, grants, personalReturns, personalRegistrations;
        private long metaGhostTouches;
        private bool npcBlocked, npcHandled, nestedDenied;
        private static readonly FieldInfo CoinPickupLatch = typeof(CurrencyPickup).GetField(
            "m_hasBeenPickedUp", BindingFlags.Instance | BindingFlags.NonPublic);
        private void LogBoth(string text) { Console.WriteLine(text); }
        private bool RecordNpcPickupDecision(PickupObject pickup, bool allowed) { return allowed; }
        private void NpcRewardPickupGate(PickupObject pickup, ref bool blocked) { blocked = npcBlocked; }
        private void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled) { handled = npcHandled; }
        private void AuthorizeNpcNestedPickup(PickupObject pickup, PlayerController player, ref bool admitted) { admitted = !nestedDenied; }
        private bool CanCollectWorldConsumable(PickupObject pickup, PlayerController player) { return true; }
        private bool TryAcquireSharedPickup(PickupState state, PickupObject pickup, PlayerController player) { return true; }
        private void CommitHostPickup(NetPickup entry, byte slot) { grants++; }
        private void SendPickupClaim(NetPickup entry) { claims++; }
        private void ObserveWorldCoin(CurrencyPickup coin) { }
        private void BeginLocalCoinClaim(WorldCoin coin, PlayerController player)
        {
            claims++;
            coin.pickup.PreventPickup = true;
            ResetCoinPickupLatch(coin.pickup);
        }
        private void GrantTeamIncome(WorldCoin coin, byte slot, uint claim, PeerHandle peer) { grants++; }
        private void GrantPersonalCoinReturn(WorldCoin coin, byte slot, uint claim, PeerHandle peer) { personalReturns++; }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            if (!ok) failures++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        }
        private CurrencyPickup Coin()
        {
            CurrencyPickup coin = new CurrencyPickup();
            uint id = (uint)coin.GetInstanceID();
            coinIdByObject[coin.GetInstanceID()] = id;
            worldCoins[id] = new WorldCoin { pickup = coin };
            return coin;
        }
        private static void Cases()
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            foreach (bool checkpoint in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Instance = plugin;
                CurrencyPickup coin = plugin.Coin();
                plugin.ClientRecoveryBlocked = !checkpoint;
                plugin.CheckpointLocalBlocked = checkpoint;
                string label = checkpoint ? "checkpoint" : "recovery";
                coin.Touch(player);
                Check(!coin.Latched, label + " refusal returns native collision latch");
                Check(plugin.claims == 0 && plugin.grants == 0 && coin.nativeCredits == 0,
                    label + " refusal never starts income or claim");
                Check(!coin.PreventPickup, label + " refusal preserves transaction hold state");
                coin.Touch(player);
                Check(!coin.Latched && plugin.claims == 0, label + " repeated blocked touch stays retryable");
                plugin.ClientRecoveryBlocked = plugin.CheckpointLocalBlocked = false;
                coin.Touch(player);
                Check(plugin.claims == 1 && coin.PreventPickup && coin.nativeCredits == 0,
                    label + " same coin claims after recovery without local credit");
                coin.Touch(player);
                Check(plugin.claims == 1, label + " pending coin does not duplicate claim");
            }
            Instance = new EtgMultiplayerPlugin { ClientRecoveryBlocked = true };
            CurrencyPickup held = Instance.Coin();
            held.PreventPickup = true;
            held.Touch(player);
            Check(held.PreventPickup && Instance.claims == 0, "existing claim hold remains closed");
            Check(!EquipmentPickupPrefix(new PickupObject(), player), "non-currency pickup remains blocked");
            Instance.ClientRecoveryBlocked = false;
            Check(EquipmentPickupPrefix(new PickupObject(), player), "untracked equipment retains normal admission");
            CurrencyPickup ghost = Instance.Coin();
            ghost.Touch(new PlayerController());
            Check(!ghost.Latched && Instance.claims == 0, "ghost collision is rearmed by currency prefix");
            ghost.Touch(player);
            Check(Instance.claims == 1, "real player can claim after ghost collision");
            foreach (bool client in new[] { false, true })
            {
                Instance = new EtgMultiplayerPlugin { IsClient = client };
                CurrencyPickup secret = Instance.Coin();
                secret.transform.position = new RoomHandler { secret = true };
                secret.Touch(player);
                Check((client ? Instance.claims : Instance.grants) == 1 && secret.nativeCredits == 0,
                    "secret coin stays in currency path client=" + client);
                Check(Instance.personalRegistrations == 0 && Instance.netPickupsByObject.Count == 0,
                    "secret coin never authors personal equipment client=" + client);
                PickupObject equipment = new PickupObject { transform = new Transform { position = secret.transform.position } };
                Check(!EquipmentPickupPrefix(equipment, player), "secret equipment still arbitrated client=" + client);
                Check(Instance.personalRegistrations == (client ? 0 : 1), "host still authors secret equipment client=" + client);
                if (client) Check(!WorldConsumableCollisionPrefix(equipment, new SpeculativeRigidbody { player = player }),
                    "client secret equipment collision still waits for personal copy");
                Instance.applyingPickupGrant = true;
                CurrencyPickup granted = new CurrencyPickup();
                int claimsBefore = Instance.claims, grantsBefore = Instance.grants;
                granted.Touch(player);
                Check(granted.nativeCredits == 1 && Instance.claims == claimsBefore && Instance.grants == grantsBefore,
                    "authorized currency grant remains native once client=" + client);
                Check(!CurrencyPickupPrefix(granted, player, false), "grant does not override previous prefix refusal client=" + client);
                Instance.nestedDenied = true;
                CurrencyPickup deniedGrant = new CurrencyPickup();
                deniedGrant.Touch(player);
                Check(deniedGrant.nativeCredits == 0 && Instance.claims == claimsBefore && Instance.grants == grantsBefore,
                    "nested NPC refusal still wins client=" + client);
            }
            foreach (bool handled in new[] { false, true })
            {
                Instance = new EtgMultiplayerPlugin { npcBlocked = !handled, npcHandled = handled };
                CurrencyPickup gated = Instance.Coin();
                gated.Touch(player);
                Check(gated.nativeCredits == 0 && Instance.claims == 0 && Instance.grants == 0,
                    "NPC currency gate remains authoritative handled=" + handled);
            }
            Instance = new EtgMultiplayerPlugin { IsClient = false };
            CurrencyPickup personal = Instance.Coin();
            Instance.worldCoins[(uint)personal.GetInstanceID()].personalOwnerSlot = 2;
            personal.Touch(player);
            Check(Instance.personalReturns == 1 && Instance.grants == 0 && personal.nativeCredits == 0,
                "host pickup of spilled coin returns only to original wallet");
            Instance = new EtgMultiplayerPlugin();
            CurrencyPickup sold = Instance.Coin(); sold.IsBeingSold = true;
            sold.Touch(player);
            Check(!sold.Latched && Instance.claims == 0 && sold.nativeCredits == 0, "sold coin still blocked");
            CurrencyPickup meta = new CurrencyPickup { IsMetaCurrency = true };
            meta.Touch(new PlayerController());
            Check(meta.nativeCredits == 0 && !meta.Latched, "meta ghost collision remains blocked");
            meta.Touch(player);
            Check(meta.nativeCredits == 1 && Instance.claims == 0, "meta real player retains native pickup");
            Instance.sessionStarted = false;
            CurrencyPickup offline = new CurrencyPickup();
            offline.Touch(player);
            Check(offline.nativeCredits == 1, "offline pickup remains native");
        }
        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.tests.coin-pickup-entry");
            MethodInfo pickup = typeof(CurrencyPickup).GetMethod("Pickup");
            harmony.Patch(pickup, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EquipmentPickupPrefix"));
            harmony.Patch(pickup, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CurrencyPickupPrefix"));
            harmony.Patch(typeof(CurrencyPickup).GetMethod("OnPreCollision", BindingFlags.Instance | BindingFlags.NonPublic),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "WorldConsumableCollisionPrefix"));
            Console.WriteLine("HARMONY " + typeof(Harmony).Assembly.GetName().Version);
            Cases();
            Console.WriteLine("COIN-ENTRY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
