using System;
using System.Collections;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int left, int top) { x = left; y = top; }
    }
    public struct Vector2 { public static Vector2 up; }
    public struct Vector3
    {
        public RoomHandler room;
        public RoomHandler GetAbsoluteRoom() { return room; }
    }
    public static class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, REWARD } }
    public enum RoomEventTriggerCondition { ON_ENEMIES_CLEARED }
    public class PrototypeRoomObjectLayer { public float delayTime = 1f; }
    public static class BraveTime { public static float DeltaTime = .1f; }
    public partial class RoomHandler
    {
        public RoomHandler area { get { return this; } }
        public IntVector2 basePosition;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
        public bool IsSealed, m_hasGivenReward, PlayerHasTakenDamageInThisRoom;
        public int rewards, numberOfTimedWavesOnDeck;
        public enum ActiveEnemyType { RoomClear }
        public List<AIActor> activeEnemies = new List<AIActor>();
        List<PrototypeRoomObjectLayer> remainingReinforcementLayers = new List<PrototypeRoomObjectLayer>();
        Func<bool> PreEnemiesCleared;
        void OnEnemiesCleared() { Complete(); }
        void DeregisterAutoAimTarget(AIActor actor) { }
        void CheckEnemyHPPercentageEvents() { }
        void ProcessRoomEvents(RoomEventTriggerCondition condition) { }
        bool TriggerReinforcementLayersOnEvent(RoomEventTriggerCondition condition) { return false; }
        bool SpawnSequentialReinforcementWaves() { return false; }
        bool counted;
        void TriggerReinforcementLayer(int index)
        {
            remainingReinforcementLayers.RemoveAt(index);
            var next = new AIActor { IgnoreForRoomClear = !counted };
            EtgMultiplayerPlugin.Register(this, next);
            activeEnemies.Add(next);
        }
        public IEnumerator Timed(bool real)
        {
            counted = real;
            var layer = new PrototypeRoomObjectLayer();
            remainingReinforcementLayers.Add(layer);
            return HandleTimedReinforcementLayer(layer);
        }
        public string GetRoomName() { return "fixture"; }
        public void Complete()
        {
            if (EtgMultiplayerPlugin.Notify(this)) NotifyPlayerRoomCleared();
            if (EtgMultiplayerPlugin.ClientWorldRewardGuard(this)) HandleRoomClearReward();
        }
    }
    public class Dungeon
    {
        public static bool IsGenerating;
        public Dungeon data { get { return this; } }
        public List<RoomHandler> rooms = new List<RoomHandler>();
    }
    public class GameManager
    {
        public enum LevelOverrideState { NONE, CHARACTER_PAST }
        public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
        public static GameManager Instance;
        public GameManager DungeonMusicController { get { return this; } }
        public void NotifyCurrentRoomEnemiesCleared() { }
        public static void BroadcastRoomTalkDoerFsmEvent(string name) { }
        public bool IsAnyPlayerInRoom(RoomHandler room) { return true; }
        public GameType CurrentGameType;
        public LevelOverrideState CurrentLevelOverrideState;
        public bool IsLoadingLevel, IsFoyer, InTutorial;
        public Dungeon Dungeon = new Dungeon();
        public PlayerController PrimaryPlayer = new PlayerController(), SecondaryPlayer;
    }
    public class Minimap { public static Minimap Instance; }
    public class AIActor { public bool IgnoreForRoomClear, IsHarmlessEnemy; }
    static class Random { public static float value { get { rolls++; return .1f; } } public static int rolls; }
    static class Time { public static float unscaledTime; }
    enum CustomSynergyType { THE_COIN_KING }
    public partial class PlayerItem { public int remainingRoomCooldown; }
    public partial class PlayerController
    {
        public RoomHandler CurrentRoom;
        public bool IsGhost, IsDead, CharacterUsesRandomGuns;
        public int NumRoomsCleared;
        public float RealtimeEnteredCurrentRoom, m_gunGameElapsed, health = .5f;
        public PlayerController healthHaver { get { return this; } }
        public PlayerController specRigidbody { get { return this; } }
        public Vector3 UnitCenter { get { return new Vector3 { room = CurrentRoom }; } }
        public List<PlayerItem> activeItems = new List<PlayerItem> { new PlayerItem() };
        public Action<PlayerController> OnRoomClearEvent;
        public static explicit operator bool(PlayerController player) { return player != null; }
        public float GetCurrentHealthPercentage() { return health; }
        internal bool HasActiveBonusSynergy(CustomSynergyType type) { return false; }
        void ChangeToRandomGun() { throw new Exception(); }
    }
    class PassiveItem { public PlayerController Owner; public string itemName; }
    partial class SpawnItemOnRoomClearItem : PassiveItem
    {
        float chanceToSpawn = .20f;
        bool requirePlayerDamaged = true;
        int spawnItemId = 73;
        public SpawnItemOnRoomClearItem(PlayerController owner) { Owner = owner; owner.OnRoomClearEvent += RoomCleared; }
    }
    class GameObject { public TComponent GetComponent<TComponent>() where TComponent : class { return new PickupObject() as TComponent; } }
    class PickupObject { public GameObject gameObject = new GameObject(); public int PickupObjectId = 73; }
    class PickupObjectDatabase { public static PickupObject GetById(int id) { if (id != 73) throw new Exception(); return new PickupObject(); } }
    class CurrencyPickup : PickupObject { }
    class DebrisObject { }
    class PickupState { public int pickupId; public byte kind; public List<int> extra = new List<int>(); }
    class LootEngine
    {
        public static int drops;
        public static DebrisObject SpawnItem(GameObject item, Vector3 position, Vector2 direction, float force,
            bool invalidUntilGrounded, bool doDefaultItemPoof)
        {
            return EtgMultiplayerPlugin.PassiveDrop(item, position, direction, force, invalidUntilGrounded, doDefaultItemPoof);
        }
        public static DebrisObject SpawnItem(GameObject item, Vector3 position, Vector2 direction, float force,
            bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableHeightBoost)
        {
            drops++;
            return new DebrisObject();
        }
    }
    public partial class EtgMultiplayerPlugin
    {
        static EtgMultiplayerPlugin Instance;
        const int MaxPeers = 3;
        class Peer { public RoomHandler room; }
        readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        RoomHandler ResolveRemoteRoom(Peer peer) { return peer.room; }
        void LogBoth(string text) { if (text.Contains("failed")) throw new Exception(text); }
        void PublishNetworkRoom(RoomHandler room) { }
        internal static bool Notify(RoomHandler room) { return SettleRoomClearSeats(room); }
        internal static void Register(RoomHandler room, AIActor actor) { BeginRoomClearCombat(room, actor); }
        bool sessionStarted = true, IsClient, localDowned, pendingStartSeen;
        float followLoadTimer = -1f;
        const float PickupWaitTtl = 12f;
        byte mySlot;
        enum ClientGameplayReadiness { Ready }
        ClientGameplayReadiness clientGameplayReadiness;
        bool CanAdmitLocalPickupDrop() { return true; }
        static byte EquipmentKind(PickupObject item) { return 4; }
        int requests;
        void QueueOwnerLootDrop(PickupState request, Vector3 point, NetworkRoom clear)
        {
            Check(clear == networkRooms[Key] && clear.clearStamp != 0, "callback sends original cycle");
            requests++;
        }
        Guid ParticipantForSlot(int slot) { return new Guid(slot, 0, 0, new byte[8]); }
        void CollectPersonalSlotOwnedIds(int slot, HashSet<int> held) { held.Add(164); }
        void ReconcileRoomMapTeleport(RoomHandler room, byte flags) { throw new Exception(); }
        internal static DebrisObject PassiveDrop(GameObject item, Vector3 point, Vector2 direction, float force, bool invalid, bool poof)
        {
            return SpawnOwnerRoomClearDrop(item, point, direction, force, invalid, poof, false, PassiveClearDrop);
        }
        readonly RoomHandler other = new RoomHandler { basePosition = new IntVector2(1, 2) };
        readonly RoomHandler target = new RoomHandler { basePosition = new IntVector2(6, 7) };
        readonly PlayerController player;
        int Key { get { return NetworkRoomKey(target.basePosition); } }
        PlayerItem Item { get { return player.activeItems[0]; } }
        static readonly List<string> failures = new List<string>();
        static void Check(bool ok, string label) { if (!ok) failures.Add(label); }
        EtgMultiplayerPlugin(bool client)
        {
            Instance = this;
            IsClient = client;
            mySlot = client ? (byte)1 : (byte)0;
            GameManager.Instance = new GameManager();
            player = GameManager.Instance.PrimaryPlayer;
            new SpawnItemOnRoomClearItem(player);
            Random.rolls = LootEngine.drops = 0;
            Enter(other);
        }
        void Enter(RoomHandler room) { player.CurrentRoom = room; player.RealtimeEnteredCurrentRoom++; }
        void Host(bool same, bool damaged, bool full)
        {
            if (same) Enter(target);
            remotePlayers[1] = new Peer { room = target };
            target.PlayerHasTakenDamageInThisRoom = damaged;
            other.PlayerHasTakenDamageInThisRoom = !damaged;
            player.health = full ? 1f : .5f;
            Item.remainingRoomCooldown = 2;
            target.Complete();
            string label = "same=" + same + " damageB=" + damaged + " full=" + full;
            Check(target.rewards == 1 && other.rewards == 0 && recentOwnerClears.Count == 1, "R1 room reward " + label);
            Check(LootEngine.drops == (same && !damaged && !full ? 1 : 0), "R1 drops=" + LootEngine.drops + " " + label);
            Check(Random.rolls == (same ? 1 : 0) && player.NumRoomsCleared == (same ? 1 : 0)
                && Item.remainingRoomCooldown == (same ? 1 : 2), "R1 personal " + label);
            target.Complete();
            Check(target.rewards == 1 && player.NumRoomsCleared == (same ? 1 : 0), "R1 duplicate " + label);
            Check(hostRoomClears[target].stamp == (same ? 19 : 18), "R1 seats");
            BeginRoomClearCombat(target, new AIActor());
            remotePlayers[1].room = other;
            Enter(target);
            target.Complete();
            Check(target.rewards == 1 && player.NumRoomsCleared == (same ? 2 : 1) && recentOwnerClears.Count == 0
                && hostRoomClears[target].stamp == 33, "R1 new combat independent of base reward");
        }
        void Page(uint sequence, ushort enemies, byte flags = 2, byte door = 0, byte stamp = 18)
        {
            byte[] packet = new byte[12 + RoomRecordSize];
            packet[6] = 1;
            BitConverter.GetBytes(sequence).CopyTo(packet, 8);
            packet[12] = 6; packet[14] = 7; packet[16] = flags; packet[17] = door;
            BitConverter.GetBytes(enemies).CopyTo(packet, 18);
            packet[20] = enemies == 0 ? stamp : (byte)0;
            HandleRoomState(packet);
        }
        void LateEntry(bool leave, bool reenter)
        {
            if (leave) Enter(target);
            Page(20, 1);
            if (leave) Enter(other);
            Page(21, 0);
            Item.remainingRoomCooldown = 2;
            Enter(target);
            if (reenter) Page(22, 0);
            Tick(); Tick();
            Check(Item.remainingRoomCooldown == 2 && requests == 0 && player.NumRoomsCleared == 0,
                "R2 late leave=" + leave + " repeat=" + reenter + " cooldown=" + Item.remainingRoomCooldown);
            Page(24, 1); Page(25, 0, stamp:34); Tick(); Tick();
            Check(Item.remainingRoomCooldown == 1 && requests == 1 && player.NumRoomsCleared == 1, "R2 new cycle once");
        }
        void Waves()
        {
            Enter(target);
            Item.remainingRoomCooldown = 2;
            Page(20, 1); Page(19, 0); Tick(); Page(21, 0, 3); Tick(); Page(22, 0, 2, 1); Tick();
            Page(23, 0, 66, 2); Tick(); Page(24, 2); Tick();
            Check(Item.remainingRoomCooldown == 2 && requests == 0, "R2 old/sealed/logical/timed wave");
            Page(25, 0); Tick(); Page(24, 1); Page(26, 0); Tick();
            Check(Item.remainingRoomCooldown == 1 && requests == 1, "R2 final open once");
        }
        void FastKill(bool present, bool silent)
        {
            if (present) Enter(target);
            Page(30, 0, stamp:0);
            NoteClientRoomClearBirth(19, new AIActor(), new Vector3 { room = target });
            NoteClientRoomClearTerminal(19, silent);
            Tick();
            Check(player.NumRoomsCleared == 0, "R2 terminal needs newer snapshot");
            Page(31, 0);
            if (!present) Enter(target);
            Tick(); Tick();
            Check(player.NumRoomsCleared == (present && !silent ? 1 : 0), "R2 fast present=" + present + " silent=" + silent);
        }
        void Exclusions()
        {
            Enter(target);
            Page(10, 1); Page(11, 0, stamp:17); Tick();
            Check(player.NumRoomsCleared == 0 && networkRoomLedger.ClientClearCycle == 1, "R2 excluded seat, fact retained");
            Page(12, 1); Page(13, 0, stamp:34); Enter(other); Enter(target); Tick();
            Check(player.NumRoomsCleared == 0 && networkRoomLedger.ClientClearCycle == 2, "R2 old entry");
            Page(14, 1); Page(15, 0, stamp:0); Tick();
            Check(player.NumRoomsCleared == 0, "R2 unseal before native clear");
            Page(16, 0, stamp:50); Tick(); Page(17, 0, stamp:50); Tick();
            Check(player.NumRoomsCleared == 1 && requests == 1, "R2 settled once");
            target.Complete();
            Check(player.NumRoomsCleared == 1 && target.rewards == 0, "R1 client native clear suppressed");
        }
        void HostWaves()
        {
            Enter(target);
            target.numberOfTimedWavesOnDeck = 1;
            Check(!SettleRoomClearSeats(target) && !hostRoomClears[target].settled, "R1 timed gap");
            target.numberOfTimedWavesOnDeck = 0;
            player.IsGhost = true;
            remotePlayers[1] = new Peer { room = other };
            remotePlayers[2] = new Peer { room = target };
            remotePlayers[3] = new Peer { room = target };
            target.Complete();
            Check(hostRoomClears[target].stamp == 28 && recentOwnerClears.Count == 2 && target.rewards == 1
                && player.NumRoomsCleared == 0, "R1 living remote seats only");
            player.IsGhost = false;
            BeginRoomClearCombat(target, new AIActor { IgnoreForRoomClear = true });
            target.Complete();
            Check(player.NumRoomsCleared == 0 && hostRoomClears[target].stamp == 28, "R1 ignored spawn cannot rearm");
            sessionStarted = false;
            other.Complete();
            Check(player.NumRoomsCleared == 1 && other.rewards == 1, "offline notification unchanged");
        }
        void Reinforcements(bool counted, bool present)
        {
            if (present) Enter(target);
            var last = new AIActor();
            target.activeEnemies.Add(last);
            target.activeEnemies.Add(new AIActor { IgnoreForRoomClear = true });
            var timed = target.Timed(counted);
            Check(timed.MoveNext(), "native timed wave armed");
            target.DeregisterEnemy(last);
            Check(player.NumRoomsCleared == 0 && target.rewards == 1, "native wave gap personal/base split");
            if (!present) Enter(target);
            Check(!timed.MoveNext(), "timed layer placed");
            SettlePendingRoomClear(target);
            if (counted)
            {
                Check(player.NumRoomsCleared == 0, "real reinforcement still live");
                target.DeregisterEnemy(target.activeEnemies[1]);
            }
            SettlePendingRoomClear(target);
            Check(player.NumRoomsCleared == (present || counted ? 1 : 0) && target.rewards == 1,
                "native only clear lost or awarded to passer-by counted=" + counted + " present=" + present);
        }
        public static string Run()
        {
            foreach (bool first in new[] { false, true }) foreach (bool second in new[] { false, true })
            {
                foreach (bool full in new[] { false, true }) new EtgMultiplayerPlugin(false).Host(first, second, full);
                new EtgMultiplayerPlugin(true).LateEntry(first, second);
                new EtgMultiplayerPlugin(true).FastKill(first, second);
                new EtgMultiplayerPlugin(false).Reinforcements(first, second);
            }
            new EtgMultiplayerPlugin(true).Waves();
            new EtgMultiplayerPlugin(true).Exclusions();
            new EtgMultiplayerPlugin(false).HostWaves();
            if (failures.Count != 0) throw new Exception(string.Join("; ", failures.ToArray()));
            return "PASS R1/R2: source-room damage and health, reward vs personal, late entry, reentry, cycles, fast terminal, stale and waves";
        }
    }
}
