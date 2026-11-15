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
        public int GetInstanceID() { return id; }
    }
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
        private sealed class WorldCoin { public CurrencyPickup pickup; public byte phase; public int floor = 1; }
        private sealed class Terminals { public bool IsTerminal(uint id) { return false; } }
        private readonly Terminals coinTerminals = new Terminals();
        private readonly Dictionary<int, uint> coinIdByObject = new Dictionary<int, uint>();
        private readonly Dictionary<uint, WorldCoin> worldCoins = new Dictionary<uint, WorldCoin>();
        private sealed class Escrow { public PickupObject pickup; }
        private sealed class PendingDrop { public Escrow escrow; }
        private readonly Dictionary<int, object> pendingLocalDrops = new Dictionary<int, object>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly HashSet<int> retiredPickupObjects = new HashSet<int>();
        private sealed class PickupState { public byte kind; }
        private static PickupState CapturePickupState(PickupObject pickup)
        { throw new NotSupportedException("No jail source in coin entry fixture"); }
        private void RegisterPersonalWorldLoot(PickupObject pickup, PickupState state, bool bossReward)
        { throw new NotSupportedException("No jail source in coin entry fixture"); }
        private sealed class NetPickup
        {
            public Guid owner;
            public bool claimed, pendingClaim;
            public PickupState state;
        }
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private int claims, grants;
        private static readonly FieldInfo CoinPickupLatch = typeof(CurrencyPickup).GetField(
            "m_hasBeenPickedUp", BindingFlags.Instance | BindingFlags.NonPublic);
        private void LogBoth(string text) { Console.WriteLine(text); }
        private bool RecordNpcPickupDecision(PickupObject pickup, bool allowed) { return allowed; }
        private void NpcRewardPickupGate(PickupObject pickup, ref bool blocked) { }
        private void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled) { }
        private void AuthorizeNpcNestedPickup(PickupObject pickup, PlayerController player, ref bool admitted) { }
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
            Console.WriteLine("HARMONY " + typeof(Harmony).Assembly.GetName().Version);
            Cases();
            Console.WriteLine("COIN-ENTRY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
