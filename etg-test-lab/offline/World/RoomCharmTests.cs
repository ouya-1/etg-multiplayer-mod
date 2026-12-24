public sealed partial class EtgMultiplayerPlugin
{
    sealed class RoomHandler
    {
        public enum ActiveEnemyType { All, RoomClear }
        public sealed class Area { public int basePosition; }
        public Area area = new Area();
        public List<AIActor> actors = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type)
        {
            return type == ActiveEnemyType.All ? actors : actors.FindAll(actor => !actor.IgnoreForRoomClear);
        }
        public int resets;
        public void ResetEnemyHPPercentage() { resets++; }
    }
    sealed class Health { public bool IsBoss, IsDead; public bool IsAlive { get { return !IsDead; } } }
    sealed class GameActorCharmEffect { }
    sealed class Settings { public GameActorCharmEffect DefaultPermanentCharmEffect = new GameActorCharmEffect(); }
    sealed class AIActor
    {
        public static float HealthModifier = 2f;
        public enum EnemyTypeIdentifier { NORMAL, SNIPER_TYPE }
        public EnemyTypeIdentifier IdentifierForEffects;
        public Health healthHaver = new Health();
        public bool IsGone, IsInReinforcementLayer, IsHarmlessEnemy, IgnoreForRoomClear;
        public bool IsNormalEnemy = true, HasBeenEngaged = true;
        public RoomHandler ParentRoom;
        public Vector2 CenterPosition;
        public int id, effects;
        public int GetInstanceID() { return id; }
        public GameActorCharmEffect applied;
        public void ApplyEffect(GameActorCharmEffect effect) { effects++; applied = effect; }
    }
    enum CustomSynergyType { SNIPER_WOLF }
    sealed class PlayerController
    {
        public RoomHandler CurrentRoom;
        public Transform transform = new Transform();
        public bool active;
        public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return active; }
    }
    sealed class YellowChamberItem
    {
        public PlayerController owner;
        public float ChanceToHappen;
        public GameActorCharmEffect CharmEffect = new GameActorCharmEffect();
    }
    static readonly System.Reflection.FieldInfo YellowChamberPlayerField = typeof(YellowChamberItem).GetField("owner");
    static readonly YellowChamberItem chamber = new YellowChamberItem();
    static YellowChamberItem ResolveYellowChamberPrefab() { return chamber; }
    static class UnityEngine
    {
        public static class Random
        {
            public static float roll;
            public static float value { get { rolls++; return roll; } }
            public static int Range(int min, int max) { selections++; return max - 1; }
        }
    }
    struct PeerHandle { public int slot; public bool IsValid { get { return slot > 0; } } }
    sealed class Peer
    {
        public bool hasPos = true;
        public int floor = 1, assignedSlot = 1, environmentInFlight;
        public float poseUpdatedAt;
        public Vector2 netPos;
        public PeerHandle handle = new PeerHandle { slot = 1 };
        public uint connectionGeneration = 1;
        public readonly EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
    }
    sealed class EnemyState { public int floor = 1; public AIActor actor; public ushort wireId; public Vector2 net; }
    static RoomHandler RemoteRoomAt(Peer remote, Dungeon dungeon) { return remote.netPos.room; }
    static int NetworkRoomKey(int origin) { return origin; }
    readonly RoomItemFloorSentinelsCore roomItemFloors = new RoomItemFloorSentinelsCore();
    readonly Dictionary<int, AIActor> remoteYellowChamberCharmed = new Dictionary<int, AIActor>();
    readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
    static readonly GameActorCharmEffect standard = new GameActorCharmEffect();
    static GameActorCharmEffect ResolveStandardCharmEffect() { return standard; }
    byte mySlot = 1;
    int myFloor = 1, hostFloorCounter = 1, sends, sentId;
    byte sentAction, ack;
    static int rolls, selections;
    bool IsLivingLocalRoomOccupant(PlayerController player) { return player != null; }
    bool IsCoopDown(int slot) { return false; }
    void SendEnvironmentTrapRequest(Transform owner, byte action)
    {
        sends++;
        sentAction = action;
        sentPacket = BuildEnvironmentTrapRequestPacket(7, owner.position, (uint)sends, action);
    }
    bool SendCustomEnvironmentTrapRequest(int id, Vector2 pos, byte action) { sends++; sentId = id; sentAction = action; return true; }

    static void CheckRoomCharms()
    {
        var room = new RoomHandler();
        room.area.basePosition = 42;
        var pos = new Vector2 { room = room };
        var other = new Vector2 { room = new RoomHandler() };
        var player = chamber.owner = GameManager.Instance.PrimaryPlayer;
        player.CurrentRoom = room;
        var client = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
        chamber.ChanceToHappen = .60f;
        UnityEngine.Random.roll = .60f;
        ClientYellowChamberEnteredCombatPrefix(chamber);
        UnityEngine.Random.roll = .5999f;
        ClientYellowChamberEnteredCombatPrefix(chamber);
        Check(rolls == 1 && client.sends == 0, "exactly 60% fails and cannot reroll at reinforcement");
        client.myFloor++;
        ClientYellowChamberEnteredCombatPrefix(chamber);
        ClientYellowChamberEnteredCombatPrefix(chamber);
        Check(rolls == 2 && client.sends == 1 && client.sentAction == 0xF4, "below 60% sends once on new floor");
        client.roomItemFloors.ResetYellowChamberFloor();
        ClientYellowChamberEnteredCombatPrefix(chamber);
        Check(rolls == 3 && client.sends == 2, "same floor after session reset");

        var host = new EtgMultiplayerPlugin();
        var peer = host.remotePlayers[1] = new Peer { netPos = pos };
        var first = new AIActor { id = 1, ParentRoom = room };
        var second = new AIActor { id = 2, ParentRoom = room };
        var late = new AIActor { id = 3, ParentRoom = room, IsInReinforcementLayer = true };
        var handle = peer.handle;
        room.actors.AddRange(new[] { first, second, late });
        host.LiveRoomClearEnemies(room);
        late.IsInReinforcementLayer = false;
        host.LiveRoomClearEnemies(room);
        ApplyYellowChamberTrapPrefix(host, 7, 1, 1, handle, other, 0xF4);
        Check(host.ack == EnvironmentAckUnknown && host.remoteYellowChamberCharmed.Count == 0, "old room cannot select in new room");
        ApplyYellowChamberTrapPrefix(host, 7, 1, 2, handle, pos, 0xF4);
        Check(second.applied == chamber.CharmEffect && second.IgnoreForRoomClear && late.effects == 0, "late layer excluded from first roll");
        host.remoteYellowChamberCharmed.Clear();
        second.IgnoreForRoomClear = false;
        ApplyYellowChamberTrapPrefix(host, 7, 1, 3, handle, pos, 0xF4);
        Check(second.effects == 1 && first.effects == 0 && late.effects == 0, "fresh transaction after cleanup cannot reselect");
        host.remotePlayers[2] = peer;
        first.healthHaver.IsBoss = true;
        ApplyYellowChamberTrapPrefix(host, 7, 2, 4, handle, pos, 0xF4);
        Check(second.effects == 1 && late.effects == 0, "one eligible enemy cannot trigger");
        first.healthHaver.IsBoss = false;
        ApplyYellowChamberTrapPrefix(host, 7, 2, 5, handle, pos, 0xF4);
        Check(second.effects == 1, "no target still spends the room attempt");
        host.remotePlayers[3] = peer;
        ApplyYellowChamberTrapPrefix(host, 7, 3, 6, handle, pos, 0xF4);
        Check(second.effects == 2, "different slot has its own roll");
        first.IsGone = true;
        second.IgnoreForRoomClear = false;
        host.roomItemFloors.ResetYellowChamberFloor();
        host.LiveRoomClearEnemies(room);
        ApplyYellowChamberTrapPrefix(host, 7, 1, 5, handle, pos, 0xF4);
        Check(late.effects == 1, "session reset forgets first wave and prior attempts");

        var sniper = new AIActor { ParentRoom = room, CenterPosition = pos, IdentifierForEffects = AIActor.EnemyTypeIdentifier.SNIPER_TYPE };
        var state = host.enemyStates[0] = new EnemyState { actor = sniper, wireId = 0, net = pos };
        client.SendSniperWolfOnEngagement(state);
        player.active = true;
        player.CurrentRoom = other.room;
        client.SendSniperWolfOnEngagement(state);
        Check(client.sends == 2, "inactive synergy or another room cannot report a sniper");
        player.CurrentRoom = room;
        client.SendSniperWolfOnEngagement(state);
        Check(client.sentId == 1 && client.sentAction == 0xB3, "wire zero encoded as a positive request");
        ApplyClientCharmStatusTrapPrefix(host, 1, 1, 6, handle, other, 0xB3);
        peer.netPos = other;
        ApplyClientCharmStatusTrapPrefix(host, 1, 1, 7, handle, pos, 0xB3);
        peer.netPos = pos;
        sniper.HasBeenEngaged = false;
        ApplyClientCharmStatusTrapPrefix(host, 1, 1, 8, handle, pos, 0xB3);
        sniper.HasBeenEngaged = true;
        host.enemyStates[1] = new EnemyState { actor = second };
        ApplyClientCharmStatusTrapPrefix(host, 2, 1, 9, handle, pos, 0xB3);
        sniper.healthHaver.IsDead = true;
        ApplyClientCharmStatusTrapPrefix(host, 1, 1, 10, handle, pos, 0xB3);
        sniper.healthHaver.IsDead = false;
        sniper.IsHarmlessEnemy = true;
        ApplyClientCharmStatusTrapPrefix(host, 1, 1, 11, handle, pos, 0xB3);
        sniper.IsHarmlessEnemy = false;
        Check(sniper.effects == 0 && second.effects == 2, "wrong room, unengaged, dead, harmless and non-sniper refused");
        ApplyClientCharmStatusTrapPrefix(host, 1, 1, 10, handle, pos, 0xB3);
        Check(sniper.applied == GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultPermanentCharmEffect, "native permanent charm on enemy zero");
        ApplyClientCharmStatusTrapPrefix(host, 1, 1, 11, handle, pos, 0xC3);
        Check(second.applied == standard && sniper.effects == 1, "ordinary charm still uses direct wire and ordinary effect");
        client.mySlot = 2;
        UnityEngine.Random.roll = .6001f;
        ClientYellowChamberEnteredCombatPrefix(chamber);
        UnityEngine.Random.roll = .5f;
        ClientYellowChamberEnteredCombatPrefix(chamber);
        Check(rolls == 4 && client.sends == 3, "another slot rolls once and above 60% fails");
        client.mySlot = 3;
        chamber.ChanceToHappen = .4f;
        ClientYellowChamberEnteredCombatPrefix(chamber);
        Check(rolls == 5 && client.sends == 3, "uses the item's actual chance rather than a hardcoded threshold");
    }
}
