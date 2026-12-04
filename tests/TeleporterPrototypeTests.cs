using System;
using System.Collections.Generic;
using System.Linq;
using Dungeonator;
using HarmonyLib;
using UnityEngine;
using Plugin = EtgMultiplayer.EtgMultiplayerPlugin;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        public struct PeerHandle { public int Value; }
        public class Peer
        {
            public int assignedSlot;
            public Guid incarnationId;
            public PeerHandle handle;
        }
        public enum SendResult { Sent, BufferConsumed, WouldBlock }
        public class Delivery
        {
            public byte[] Packet;
            public int? Recipient;
            public bool Broadcast;
        }
        private static readonly CompatPickupWireMap pickupWireMap = InstalledPickupFixture.Build(new TeleporterPrototypeItem { PickupObjectId = 449 });
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted = true, IsClient, hosting, HasManualPeer = true;
        public uint sessionEpoch = 1;
        public int myFloor = 1, hostFloorCounter = 1;
        private bool recoveryRuntimeEnabled;
        private bool ClientRecoveryBlocked { get { return false; } }
        private uint DurableActiveItemOrdinal() { return uint.MaxValue; }
        public byte mySlot;
        public PeerHandle manualPeer = new PeerHandle { Value = 0 };
        private const int MaxPeers = 3;
        private const float EffectCauseSeconds = 4f;
        private int applyingEffectSlot = -1, effectCauseSlot = -1;
        private string applyingEffectCause = "outside";
        private float effectCauseUntil;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Queue<PlayerItemPoofWire.Record> playerItemPoofQueue = new Queue<PlayerItemPoofWire.Record>();
        private uint playerItemPoofNextSeq;
        private long playerItemPoofCaptured;
        public readonly Dictionary<int, Vector2> Positions = new Dictionary<int, Vector2>();
        public readonly HashSet<int> Down = new HashSet<int>();
        public readonly List<byte[]> Sent = new List<byte[]>();
        public readonly List<Delivery> Deliveries = new List<Delivery>();
        public bool RefuseSend;
        public int EyeCreates;
        public RoomHandler EyeRoom;
        public GameManager Manager;
        public Guid Incarnation = new Guid("00000000-0000-0000-0000-000000001063");
        private Guid EnsureLocalIncarnation() { return Incarnation; }
        public void Activate() { Instance = this; GameManager.Instance = Manager; }
        private bool IsCoopDown(int slot) { return Down.Contains(slot); }
        private bool IsRoomOccupiedForReset(RoomHandler room, bool dependencies)
        { return EscapeRoomOccupied(room, dependencies); }
        private void DeferGripMasterRoomReset(RoomHandler room, bool force) { }
        private bool TryCoopPosition(int slot, out Vector2 point)
        {
            if (slot == mySlot) { point = Manager.PrimaryPlayer.CenterPosition; return true; }
            return Positions.TryGetValue(slot, out point);
        }
        private void LogBoth(string message) { }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer)
        {
            if (RefuseSend) return SendResult.WouldBlock;
            RecordDelivery(packet, peer.Value, false); FixtureEvents.Items.Add("answer"); return SendResult.Sent;
        }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { RecordDelivery(packet, peer.Value, false); }
        private void BroadcastWorldPacket(byte[] packet) { RecordDelivery(packet, null, true); }
        private void RecordDelivery(byte[] packet, int? recipient, bool broadcast)
        {
            byte[] copy = (byte[])packet.Clone();
            Sent.Add(copy); Deliveries.Add(new Delivery { Packet = copy, Recipient = recipient, Broadcast = broadcast });
        }
        private RoomHandler CreateTeleporterEyeRoom() { EyeCreates++; return EyeRoom; }
        public void Connect(int slot)
        {
            Peer peer = new Peer { assignedSlot = slot, incarnationId = Incarnation, handle = new PeerHandle { Value = slot } };
            peers[new PeerHandle { Value = slot }] = peer;
            participants[Incarnation] = peer;
            remotePlayers[slot] = peer;
        }
        public void ReceiveRequest(byte[] packet, int slot) { Activate(); HandleActiveItemUse(packet, new PeerHandle { Value = slot }); }
        public void ReceiveResult(byte[] packet) { Activate(); HandleActiveItemUsed(packet); }
        public byte Pick(TeleporterPrototypeItem item, RoomHandler source, byte flags, out RoomHandler target)
        {
            Activate(); target = PickTeleporterDestination(item, source, flags); return pendingTeleporterResult;
        }
        public byte[] Latest { get { return Sent.Count == 0 ? null : Sent[Sent.Count - 1]; } }
        public uint Ordinal { get { return activeItemUseOrdinal; } }
        public int Pending { get { return activeItemPending.Count; } }
        public int Uses { get { return teleporterUses.Count; } }
        public long Executed { get { return activeItemUseExecuted; } }
        public int EffectSlot { get { return applyingEffectSlot; } }
        public string EffectCause { get { return applyingEffectCause; } }
        public int AnswerCount { get { return ActiveItemAnswerTable(1, Incarnation).Count; } }
        public PlayerItemPoofWire.Record[] Poofs { get { return playerItemPoofQueue.ToArray(); } }
        public bool Confirmed(uint ordinal)
        {
            ActiveItemAnswer answer;
            return ActiveItemAnswerTable(1, Incarnation).TryGetValue(ordinal, out answer) && answer.confirmed;
        }
        public void ReplayAnswers() { Activate(); ResendUnconfirmedActiveItemAnswers(ActiveItemAnswerTable(1, Incarnation), Time.unscaledTime); }
        public void AbandonPending() { activeItemPending.Clear(); }
        public void FillAnswerCapacity()
        {
            for (uint ordinal = 2; ordinal <= 32; ordinal++)
                RememberActiveItemAnswer(1, Incarnation, 449, ordinal, ActiveProfileEscape, 0,
                    Vector2.zero, Vector2.zero, ActiveItemResultRejected, ActiveItemReasonProfile, false);
        }
        public bool ReclaimAnswer() { return EnsureActiveItemAnswerRoom(Incarnation, ActiveItemAnswerTable(1, Incarnation)); }
        public void RetireWorldGeneration() { activeItemAnswerGeneration++; }
        public bool Apply(TeleporterPrototypeItem item, Vector2 position, int slot, uint ordinal, byte result)
        {
            Activate(); return ApplyEscapeOnThisProcess(item, position, slot, ordinal, result);
        }
        public byte[] Remember(int slot, uint ordinal, byte flags, byte outcome, byte reason, bool unknown)
        {
            Activate(); pendingTeleporterResult = TeleporterEye | TeleporterHalfCooldown;
            RememberActiveItemAnswer(slot, Incarnation, 449, ordinal, ActiveProfileEscape, flags,
                new Vector2(2, 2), new Vector2(82, 2), outcome, reason, unknown);
            return ActiveItemAnswerTable(slot, Incarnation)[ordinal].packet;
        }
        public void Reanswer(uint ordinal)
        {
            pendingTeleporterResult = TeleporterNextFloor;
            AnswerActiveItemUse(1, Incarnation, 449, ordinal, ActiveProfileEscape, 0,
                new Vector2(99, 99), new Vector2(99, 99), ActiveItemResultExecuted, ActiveItemReasonNone);
        }
        public static void Install(Harmony harmony) { new EtgMultiplayerPlugin().InstallTeleporterFixture(harmony); }
    }
    public static class PlayerItemPoofWire
    {
        public struct Record { public uint itemId, eventSeq; public string field; public float x, y, z; }
    }
}

public class Gun : PickupObject { }
public static class TeleporterPrototypeTests
{
    private static int checks, failures, errors;
    private static readonly List<Plugin> nodes = new List<Plugin>();
    private static void Check(string name, bool condition)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    private static void Case(string name, Action action)
    {
        try { action(); }
        catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " " + error); }
    }
    private static RoomHandler Room(string name, int horizontal, bool combat)
    {
        return new RoomHandler {
            area = new RoomArea { PrototypeRoomName = name, basePosition = new IntVector2(horizontal, 0),
                PrototypeRoomCategory = combat ? PrototypeDungeonRoom.RoomCategory.NORMAL : PrototypeDungeonRoom.RoomCategory.CONNECTOR },
            IsStandardRoom = combat, EverHadEnemies = combat, enemies = combat, Cell = new IntVector2(horizontal + 2, 2) };
    }
    private static Plugin Node(bool client)
    {
        var node = new Plugin { IsClient = client, hosting = !client, mySlot = client ? (byte)1 : (byte)0,
            Manager = new GameManager() };
        RoomHandler source = Room("source", 0, false);
        RoomHandler combat = Room("combat", 20, true);
        RoomHandler shop = Room("shop", 40, false); shop.IsShop = true;
        RoomHandler secret = Room("secret", 60, false); secret.IsSecretRoom = true; secret.secretRoomManager = new SecretRoomManager();
        RoomHandler foyer = Room("foyer", 80, false);
        node.Manager.Dungeon.data.rooms.AddRange(new[] { source, combat, shop, secret, foyer });
        node.Manager.Dungeon.data.Entrance = source;
        node.Manager.PrimaryPlayer = new PlayerController { CurrentRoom = source };
        node.Manager.PrimaryPlayer.transform.position = new Vector2(2, 2);
        node.Manager.PrimaryPlayer.stats.Coolness = 4f;
        node.Manager.Dungeon.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.CASTLEGEON;
        node.EyeRoom = Room("eye", 100, false);
        node.EyeRoom.area.dimensions = new IntVector2(24, 24);
        node.Positions[1] = new Vector2(2, 2);
        node.Connect(1);
        node.Activate(); ChestTeleporterItem.BossFoyer = foyer;
        nodes.Add(node);
        return node;
    }
    private static void Reset()
    {
        nodes.Clear(); FixtureScheduler.Reset(); FixtureEvents.Items.Clear(); StaticReferenceManager.Projectiles.Clear();
        GameStatsManager.Instance = new GameStatsManager(); Pixelator.Instance = new Pixelator(); GameManager.SavedTileset = null;
        Plugin.Instance = null; PickupObjectDatabase.Item = null; ChestTeleporterItem.BossFoyer = null;
        UnityEngine.Random.Set(.03f, 0, 0, 0, 0, 0, 0);
    }
    private static TeleporterPrototypeItem Item(PlayerController owner)
    {
        return new TeleporterPrototypeItem { PickupObjectId = 449, LastOwner = owner, TelefragVFXPrefab = new GameObject { name = "telefrag" },
            ChanceToGoToNextFloor = .01f, ChanceToGoToEyeballRoom = .01f,
            ChanceToGoToSpecialRoom = .1f, ChanceToGoToBossFoyer = .05f, ChanceToGoToSecretFloor = .01f };
    }
    private static void Random(float value) { UnityEngine.Random.Set(value, 1, 0, 1, 0, 0, 0, 0, 0); }
    private static byte[] Use(Plugin client, TeleporterPrototypeItem item, bool synergy, bool combat)
    {
        client.Activate(); PlayerController player = client.Manager.PrimaryPlayer;
        player.Synergy = synergy; player.IsInCombat = combat;
        item.FixtureUse(player);
        return client.Latest == null ? new byte[28] : (byte[])client.Latest.Clone();
    }
    private static void Advance(float seconds)
    {
        int frames = (int)Math.Ceiling(seconds / .01f);
        for (int frame = 0; frame < frames; frame++) FixtureScheduler.Tick(seconds / frames);
    }
    private static void Thresholds()
    {
        float[] values = { 0f, .0099f, .01f, .0199f, .02f, .1199f, .12f, .129f, .1699f, .17f, .9f };
        foreach (float value in values)
        foreach (bool synergy in new[] { false, true })
        foreach (bool combat in new[] { false, true })
        {
            Reset(); Plugin native = Node(false); TeleporterPrototypeItem original = Item(native.Manager.PrimaryPlayer);
            native.Manager.PrimaryPlayer.Synergy = synergy; native.Manager.PrimaryPlayer.IsInCombat = combat;
            Random(value); original.FixtureUse(native.Manager.PrimaryPlayer);
            string[] expectedRng = UnityEngine.Random.Calls.ToArray();
            int nativeNext = native.Manager.NextLoads;
            bool nativeEye = original.EyeCalls > 0;
            string nativeRoom = (native.Manager.PrimaryPlayer.TeleportTarget ?? native.Manager.PrimaryPlayer.CurrentRoom).area.PrototypeRoomName;
            float nativeCooldown = original.CurrentDamageCooldown;
            Reset(); Plugin host = Node(false); TeleporterPrototypeItem database = Item(host.Manager.PrimaryPlayer);
            Random(value); RoomHandler target;
            byte result = host.Pick(database, host.Manager.Dungeon.data.Entrance, (byte)((synergy ? 1 : 0) | (combat ? 2 : 0)), out target);
            string label = "threshold-" + value + "-synergy" + synergy + "-combat" + combat;
            int expectedDestination = nativeNext > 0 ? 3 : nativeEye ? 2 : nativeRoom != "source" ? 0 : 1;
            Check(label + "-destination", (result & 7) == expectedDestination
                && (target == null || target.area.PrototypeRoomName == nativeRoom));
            Check(label + "-native-rng", UnityEngine.Random.Calls.SequenceEqual(expectedRng));
            Check(label + "-cooldown", ((result & 8) != 0) == (nativeCooldown < 80f));
        }
    }
    private static void SpecialCases()
    {
        foreach (GlobalDungeonData.ValidTilesets tileset in new[] { GlobalDungeonData.ValidTilesets.FORGEGEON, GlobalDungeonData.ValidTilesets.HELLGEON })
        {
            Reset(); Plugin host = Node(false); host.Manager.Dungeon.tileIndices.tilesetId = tileset;
            TeleporterPrototypeItem item = Item(host.Manager.PrimaryPlayer);
            Random(.005f); item.FixtureUse(host.Manager.PrimaryPlayer);
            Check("native-noop-" + tileset, host.Manager.NextLoads == 0 && item.EffectCalls == 0 && item.CurrentDamageCooldown == 80f);
            Random(.005f); RoomHandler target; byte result = host.Pick(item, host.Manager.Dungeon.data.Entrance, 1, out target);
            Check("product-noop-" + tileset, result == 1 && target == null && UnityEngine.Random.ValueReads == 1);
        }
        foreach (float value in new[] { .03f, .14f })
        {
            Reset(); Plugin host = Node(false); host.Manager.Dungeon.data.rooms.RemoveRange(1, 4); ChestTeleporterItem.BossFoyer = null;
            TeleporterPrototypeItem item = Item(host.Manager.PrimaryPlayer); host.Manager.PrimaryPlayer.Synergy = true;
            Random(value); item.FixtureUse(host.Manager.PrimaryPlayer);
            Check("native-empty-half-" + value, item.CurrentDamageCooldown == 40f && host.Manager.PrimaryPlayer.Teleports == 0);
            Random(value); RoomHandler target; byte result = host.Pick(item, host.Manager.Dungeon.data.Entrance, 1, out target);
            Check("product-empty-half-" + value, result == 9 && target == null);
        }
        Reset(); Plugin many = Node(false); TeleporterPrototypeItem manyItem = Item(many.Manager.PrimaryPlayer);
        RoomHandler extraSecret = Room("second-secret", 120, false);
        extraSecret.IsSecretRoom = true; extraSecret.secretRoomManager = new SecretRoomManager();
        many.Manager.Dungeon.data.rooms.Add(extraSecret);
        Random(.03f); manyItem.FixtureUse(many.Manager.PrimaryPlayer);
        string selectedSecret = many.Manager.PrimaryPlayer.TeleportTarget.area.PrototypeRoomName;
        Random(.03f); RoomHandler actualSecret;
        many.Pick(manyItem, many.Manager.Dungeon.data.Entrance, 0, out actualSecret);
        Check("last-secret-native-selection", actualSecret != null && actualSecret.area.PrototypeRoomName == selectedSecret);
        Reset(); Plugin node = Node(false); TeleporterPrototypeItem nativeItem = Item(node.Manager.PrimaryPlayer);
        node.Manager.Dungeon.data.Entrance.CompletelyPreventLeaving = true;
        Random(.5f); nativeItem.FixtureUse(node.Manager.PrimaryPlayer);
        Check("native-prevent-leaving-no-rng", UnityEngine.Random.ValueReads == 0 && node.Manager.PrimaryPlayer.Teleports == 0);
        Random(.5f); RoomHandler missing; node.Pick(nativeItem, node.Manager.Dungeon.data.Entrance, 0, out missing);
        Check("product-prevent-leaving-no-rng", missing == null && UnityEngine.Random.ValueReads == 0);
        foreach (GlobalDungeonData.ValidTilesets tileset in new[] { GlobalDungeonData.ValidTilesets.CASTLEGEON, GlobalDungeonData.ValidTilesets.GUNGEON })
        {
            Reset(); node = Node(false); node.Manager.Dungeon.tileIndices.tilesetId = tileset; nativeItem = Item(node.Manager.PrimaryPlayer);
            Random(.125f); nativeItem.FixtureUse(node.Manager.PrimaryPlayer);
            Check("asset-secret-shadowed-native-" + tileset, node.Manager.CustomLoads == 0 && node.Manager.PrimaryPlayer.TeleportTarget.area.PrototypeRoomName == "foyer");
            Random(.125f); byte result = node.Pick(nativeItem, node.Manager.Dungeon.data.Entrance, 0, out missing);
            Check("asset-secret-shadowed-product-" + tileset, result == 0 && missing.area.PrototypeRoomName == "foyer");
            nativeItem.ChanceToGoToBossFoyer = 0f;
            Random(.125f); nativeItem.FixtureUse(node.Manager.PrimaryPlayer);
            Check("synthetic-secret-native-" + tileset, node.Manager.CustomScene == (tileset == GlobalDungeonData.ValidTilesets.CASTLEGEON ? "tt_sewer" : "tt_cathedral")
                && GameManager.SavedTileset == GlobalDungeonData.ValidTilesets.CATHEDRALGEON);
            Random(.125f); result = node.Pick(nativeItem, node.Manager.Dungeon.data.Entrance, 0, out missing);
            Check("synthetic-secret-product-" + tileset, result == (tileset == GlobalDungeonData.ValidTilesets.CASTLEGEON ? 4 : 5));
        }
    }
    private static void MetadataAndRetry()
    {
        Reset(); Plugin host = Node(false); Plugin client = Node(true);
        TeleporterPrototypeItem database = Item(host.Manager.PrimaryPlayer); PickupObjectDatabase.Item = database;
        TeleporterPrototypeItem owned = Item(client.Manager.PrimaryPlayer);
        byte[] request = Use(client, owned, true, true);
        Check("prefix-metadata-pending-cooldown", request[26] == 3 && client.Pending == 1 && owned.CurrentDamageCooldown == 80f
            && client.Manager.PrimaryPlayer.Teleports == 0);
        Random(.015f); host.ReceiveRequest(request, 1); byte[] answer = (byte[])host.Latest.Clone();
        Check("metadata-owner-flags-and-result", answer.Length == 28 && answer[25] == 1 && answer[26] == 3 && answer[27] == 8);
        Check("combat-eye-falls-special", (int)BitConverter.ToSingle(answer, 16) == 60 && host.EyeCreates == 0);
        Check("host-native-unlock-secret", host.Manager.Dungeon.data.rooms[3].Unlocks == 1 && host.Manager.Dungeon.data.rooms[3].secretRoomManager.doorObjects[0].Opens == 1);
        int draws = UnityEngine.Random.ValueReads; Time.unscaledTime += .3f; host.ReceiveRequest(request, 1);
        Check("request-retry-no-reroll-or-execute", host.Executed == 1 && UnityEngine.Random.ValueReads == draws && host.Latest.SequenceEqual(answer));
        client.AbandonPending(); client.ReceiveResult(answer);
        Check("late-result-native-escape-and-half", client.Manager.PrimaryPlayer.Teleports == 1 && owned.CurrentDamageCooldown == 40f
            && client.Manager.PrimaryPlayer.specRigidbody.Velocity == Vector2.zero && client.Manager.PrimaryPlayer.knockbackDoer.Invulnerabilities == 1);
        Advance(1.52f);
        byte[] receipt = (byte[])client.Latest.Clone();
        Check("late-ack-flags", receipt[26] == 131 && receipt[6] == 1);
        client.ReceiveResult(answer);
        Check("result-retry-no-second-move-or-credit", client.Manager.PrimaryPlayer.Teleports == 1 && owned.CurrentDamageCooldown == 40f && client.Latest.SequenceEqual(receipt));
        host.ReceiveRequest(receipt, 1); host.ReceiveRequest(receipt, 1);
        Check("ack-retry-settles-without-execute", host.Confirmed(1) && host.Executed == 1 && UnityEngine.Random.ValueReads == draws);
        int sent = host.Sent.Count; Time.unscaledTime += 2f; host.ReplayAnswers();
        Check("settled-answer-no-resend", host.Sent.Count == sent);
        byte[] first = host.Remember(1, 99, 3, 1, 0, false); host.Reanswer(99);
        Check("answer-first-metadata-wins", host.Latest.SequenceEqual(first) && host.Latest[27] == 10);
        Check("unknown-no-executed-metadata", host.Remember(1, 100, 3, 1, 0, true)[27] == 0);
        byte[] rejected = host.Remember(1, 101, 3, 0, 5, false);
        Check("rejected-flags-without-route", rejected[26] == 3 && rejected[27] == 0);
    }
    private static void WorldAndDelay()
    {
        foreach (string staying in new[] { "none", "host", "peer" })
        foreach (bool synergy in new[] { false, true })
        {
            bool occupied = staying != "none";
            string label = occupied.ToString() + synergy + (staying == "peer" ? "-peer" : "");
            Reset(); Plugin host = Node(false); Plugin client = Node(true);
            RoomHandler source = host.Manager.Dungeon.data.rooms[0], destination = host.Manager.Dungeon.data.rooms[1];
            source.enemies = source.EverHadEnemies = true;
            host.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
            client.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
            if (staying != "host")
            {
                host.Manager.PrimaryPlayer.CurrentRoom = destination;
                host.Manager.PrimaryPlayer.transform.position = new Vector2(28, 2);
            }
            if (staying == "peer") host.Positions[2] = new Vector2(3, 3);
            Projectile sourceShot = new Projectile(), otherShot = new Projectile();
            sourceShot.transform.position = new Vector2(2, 2); otherShot.transform.position = new Vector2(22, 2);
            StaticReferenceManager.Projectiles.AddRange(new[] { sourceShot, otherShot });
            TeleporterPrototypeItem database = Item(host.Manager.PrimaryPlayer); PickupObjectDatabase.Item = database;
            int observedSlot = -99;
            var first = new AIActor(); var second = new AIActor();
            first.healthHaver.OnDamage = delegate { observedSlot = host.EffectSlot; };
            destination.Actors.AddRange(new[] { first, second });
            byte[] request = Use(client, Item(client.Manager.PrimaryPlayer), synergy, false);
            Random(.9f); host.ReceiveRequest(request, 1); byte[] answer = (byte[])host.Latest.Clone();
            Check("telefrag-waits-" + label, first.healthHaver.Hits + second.healthHaver.Hits == 0);
            client.ReceiveResult(answer);
            Advance(.64f);
            host.Positions[1] = client.Manager.PrimaryPlayer.CenterPosition;
            host.Activate(); Advance(.84f);
            Check("telefrag-before-deadline-" + label, first.healthHaver.Hits + second.healthHaver.Hits == 0);
            Advance(.04f);
            host.ReceiveRequest(client.Latest, 1); FixtureScheduler.Tick(.01f);
            Check("source-occupancy-" + label, source.Resets == (occupied ? 0 : 1) && sourceShot.Deaths == (occupied ? 0 : 1) && otherShot.Deaths == 0);
            Check("telefrag-native-kind-" + label, first.healthHaver.Hits == 1 && second.healthHaver.Hits == (synergy ? 1 : 0));
            Check("telefrag-harmony-poof-" + label, host.Poofs.Length == (synergy ? 2 : 1)
                && host.Poofs[0].field == "TelefragVFXPrefab" && host.Poofs[0].itemId == 449 && host.Poofs[0].x == 24);
            Plugin.Delivery[] flashes = host.Deliveries.Where(delivery => delivery.Packet.Length >= 28
                && delivery.Packet[4] == 0x5e && delivery.Packet[27] == 6).ToArray();
            Check("telefrag-harmony-flash-" + label, flashes.Length == (synergy ? 1 : 0)
                && flashes.All(delivery => !delivery.Broadcast && delivery.Recipient == 1 && delivery.Packet[25] == 1)
                && Pixelator.Instance.WhiteFlashes == 0);
            Check("telefrag-owner-scope-restored-" + label, observedSlot == 1 && host.EffectSlot == -1 && host.EffectCause == "outside");
        }
    }
    private static void ArrivalAndDelay()
    {
        foreach (bool synergy in new[] { false, true })
        foreach (bool arrives in new[] { false, true })
        {
            string label = synergy + "-" + arrives;
            Reset(); Plugin host = Node(false); Plugin client = Node(true);
            RoomHandler destination = host.Manager.Dungeon.data.rooms[1];
            host.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
            client.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
            var first = new AIActor(); var second = new AIActor();
            destination.Actors.AddRange(new[] { first, second });
            PickupObjectDatabase.Item = Item(host.Manager.PrimaryPlayer);
            byte[] request = Use(client, Item(client.Manager.PrimaryPlayer), synergy, false);
            host.RefuseSend = true;
            Random(.9f); host.ReceiveRequest(request, 1);
            FixtureScheduler.Tick(2f);
            Check("arrival-slow-result-no-damage-" + label,
                first.healthHaver.Hits + second.healthHaver.Hits == 0 && host.Poofs.Length == 0
                && host.Deliveries.Count == 0 && client.Manager.PrimaryPlayer.Teleports == 0);
            if (!arrives)
            {
                FixtureScheduler.Tick(4.1f); FixtureScheduler.Tick(1.6f);
                Check("arrival-never-arrived-no-damage-" + label,
                    first.healthHaver.Hits + second.healthHaver.Hits == 0 && host.Poofs.Length == 0
                    && host.Deliveries.Count == 0 && client.Manager.PrimaryPlayer.Teleports == 0);
                continue;
            }
            host.RefuseSend = false;
            host.ReplayAnswers();
            byte[] answer = (byte[])host.Latest.Clone();
            client.ReceiveResult(answer);
            Check("arrival-result-moves-before-damage-" + label,
                client.Manager.PrimaryPlayer.Teleports == 1 && first.healthHaver.Hits + second.healthHaver.Hits == 0);
            Advance(1.52f);
            byte[] receipt = (byte[])client.Latest.Clone();
            host.ReceiveRequest(receipt, 1);
            FixtureScheduler.Tick(.01f);
            Check("arrival-unobserved-no-damage-" + label,
                first.healthHaver.Hits + second.healthHaver.Hits == 0 && host.Poofs.Length == 0 && host.Confirmed(1));
            host.Positions[1] = client.Manager.PrimaryPlayer.CenterPosition;
            FixtureScheduler.Tick(.01f);
            Check("arrival-native-effect-after-delay-" + label,
                first.healthHaver.Hits == 1 && second.healthHaver.Hits == (synergy ? 1 : 0)
                && host.Poofs.Length == (synergy ? 2 : 1));
            Check("arrival-flash-after-delay-" + label,
                host.Deliveries.Count(delivery => delivery.Packet[4] == 0x5e && delivery.Packet[27] == 6)
                == (synergy ? 1 : 0));
            host.ReceiveRequest(request, 1);
            client.ReceiveResult(answer);
            host.ReceiveRequest(receipt, 1);
            FixtureScheduler.Tick(2f);
            Check("arrival-duplicates-never-repeat-" + label,
                first.healthHaver.Hits == 1 && second.healthHaver.Hits == (synergy ? 1 : 0)
                && client.Manager.PrimaryPlayer.Teleports == 1 && host.Executed == 1);
        }
    }
    private static void SameRoomAndAsync()
    {
        foreach (bool synergy in new[] { false, true })
        foreach (bool delayedMovement in new[] { false, true })
        {
            Reset(); Plugin host = Node(false); Plugin client = Node(true);
            RoomHandler destination = host.Manager.Dungeon.data.rooms[1];
            host.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
            client.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
            host.Positions[1] = new Vector2(22, 2);
            PlayerController player = client.Manager.PrimaryPlayer;
            player.CurrentRoom = client.Manager.Dungeon.data.rooms[1];
            player.transform.position = new Vector2(22, 2);
            var first = new AIActor(); var second = new AIActor();
            destination.Actors.AddRange(new[] { first, second });
            PickupObjectDatabase.Item = Item(host.Manager.PrimaryPlayer);
            byte[] request = Use(client, Item(player), synergy, true);
            host.RefuseSend = true;
            Random(.9f); host.ReceiveRequest(request, 1);
            Advance(1.51f);
            Check("same-room-result-withheld-no-telefrag-" + synergy,
                first.healthHaver.Hits + second.healthHaver.Hits == 0 && host.Poofs.Length == 0
                && player.Teleports == 0 && !host.Confirmed(1));
            host.RefuseSend = false; host.ReplayAnswers();
            byte[] answer = (byte[])host.Latest.Clone();
            player.PauseTeleport = delayedMovement;
            client.ReceiveResult(answer); client.ReceiveResult(answer);
            int sentBefore = client.Sent.Count;
            Advance(.64f);
            Check("same-room-native-position-write-" + synergy + "-" + delayedMovement,
                player.Teleports == 1 && player.Movements == (delayedMovement ? 0 : 1));
            Advance(.84f);
            host.ReceiveRequest(client.Latest, 1); FixtureScheduler.Tick(.01f);
            Check("same-room-before-native-deadline-" + synergy,
                first.healthHaver.Hits + second.healthHaver.Hits == 0 && client.Sent.Count == sentBefore);
            Advance(.04f);
            if (delayedMovement)
            {
                host.ReceiveRequest(client.Latest, 1); FixtureScheduler.Tick(.01f);
                Check("same-room-async-blocked-no-telefrag-" + synergy,
                    !host.Confirmed(1) && player.Movements == 0
                    && first.healthHaver.Hits + second.healthHaver.Hits == 0);
                player.PauseTeleport = false;
                Advance(.54f);
            }
            byte[] receipt = (byte[])client.Latest.Clone();
            host.ReceiveRequest(receipt, 1); FixtureScheduler.Tick(.01f);
            Check("same-room-native-deadline-effect-" + synergy,
                host.Confirmed(1) && player.Movements == 1 && first.healthHaver.Hits == 1
                && second.healthHaver.Hits == (synergy ? 1 : 0));
            host.ReceiveRequest(request, 1); client.ReceiveResult(answer); host.ReceiveRequest(receipt, 1);
            Advance(.2f);
            Check("same-room-duplicates-do-not-repeat-" + synergy,
                player.Teleports == 1 && player.Movements == 1 && first.healthHaver.Hits == 1
                && second.healthHaver.Hits == (synergy ? 1 : 0) && host.Executed == 1);
        }
    }
    private static void ReceiptIdentity()
    {
        Reset(); Plugin host = Node(false); Plugin client = Node(true);
        RoomHandler destination = host.Manager.Dungeon.data.rooms[1];
        host.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
        client.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
        var enemy = new AIActor(); destination.Actors.Add(enemy);
        PickupObjectDatabase.Item = Item(host.Manager.PrimaryPlayer);
        byte[] request = Use(client, Item(client.Manager.PrimaryPlayer), false, false);
        Random(.9f); host.ReceiveRequest(request, 1);
        client.ReceiveResult(host.Latest); Advance(1.52f);
        byte[] receipt = (byte[])client.Latest.Clone();
        host.Positions[1] = client.Manager.PrimaryPlayer.CenterPosition;
        byte[] wrongOrdinal = (byte[])receipt.Clone();
        Array.Copy(BitConverter.GetBytes(2u), 0, wrongOrdinal, 12, 4);
        host.ReceiveRequest(wrongOrdinal, 1); FixtureScheduler.Tick(.01f);
        Check("receipt-other-ordinal-does-not-release", enemy.healthHaver.Hits == 0 && !host.Confirmed(1));
        host.Connect(2); host.ReceiveRequest(receipt, 2); FixtureScheduler.Tick(.01f);
        Check("receipt-other-user-does-not-release", enemy.healthHaver.Hits == 0 && !host.Confirmed(1));
        host.ReceiveRequest(receipt, 1); FixtureScheduler.Tick(.01f);
        Check("receipt-matching-user-and-ordinal-releases", enemy.healthHaver.Hits == 1 && host.Confirmed(1));
    }
    private static void ConfirmedBeforeWorldTick()
    {
        foreach (bool arrives in new[] { false, true })
        {
            Reset(); Plugin host = Node(false); Plugin client = Node(true);
            RoomHandler destination = host.Manager.Dungeon.data.rooms[1];
            host.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
            client.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
            var enemy = new AIActor(); destination.Actors.Add(enemy);
            PickupObjectDatabase.Item = Item(host.Manager.PrimaryPlayer);
            byte[] request = Use(client, Item(client.Manager.PrimaryPlayer), false, false);
            Random(.9f); host.ReceiveRequest(request, 1); client.ReceiveResult(host.Latest);
            host.FillAnswerCapacity(); Advance(1.52f);
            host.ReceiveRequest(client.Latest, 1);
            Check("confirmed-world-pending-not-reclaimed-" + arrives,
                host.Confirmed(1) && !host.ReclaimAnswer() && host.AnswerCount == 32);
            if (arrives) host.Positions[1] = client.Manager.PrimaryPlayer.CenterPosition;
            Advance(arrives ? .02f : 4.5f);
            Check("world-finished-releases-answer-" + arrives,
                enemy.healthHaver.Hits == (arrives ? 1 : 0) && host.ReclaimAnswer() && host.AnswerCount == 31);
        }
    }
    private static void ArrivalBeforeDeadlineLateReceipt()
    {
        foreach (float resultDelay in new[] { 3.8f, 4.8f, 5.5f })
        foreach (bool synergy in new[] { false, true })
        foreach (string retirement in new[] { "none", "generation", "incarnation" })
        {
            Reset(); Plugin host = Node(false); Plugin client = Node(true);
            RoomHandler source = host.Manager.Dungeon.data.rooms[0], destination = host.Manager.Dungeon.data.rooms[1];
            source.enemies = source.EverHadEnemies = true;
            host.Manager.PrimaryPlayer.CurrentRoom = destination;
            host.Manager.PrimaryPlayer.transform.position = new Vector2(28, 2);
            host.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
            client.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
            var shot = new Projectile(); shot.transform.position = new Vector2(2, 2);
            StaticReferenceManager.Projectiles.Add(shot);
            var first = new AIActor(); var second = new AIActor();
            destination.Actors.AddRange(new[] { first, second });
            PickupObjectDatabase.Item = Item(host.Manager.PrimaryPlayer);
            byte[] request = Use(client, Item(client.Manager.PrimaryPlayer), synergy, false);
            Random(.9f); host.ReceiveRequest(request, 1); byte[] answer = (byte[])host.Latest.Clone();
            Advance(resultDelay); client.ReceiveResult(answer);
            Advance(.64f); host.Positions[1] = client.Manager.PrimaryPlayer.CenterPosition;
            FixtureScheduler.Tick(.01f);
            string label = resultDelay + "-" + synergy + "-" + retirement;
            Check("late-receipt-arrival-observed-without-effect-" + label,
                client.Manager.PrimaryPlayer.Movements == 1 && first.healthHaver.Hits + second.healthHaver.Hits == 0
                && source.Resets == 0 && shot.Deaths == 0);
            if (retirement == "generation") host.RetireWorldGeneration();
            if (retirement == "incarnation") { host.Incarnation = Guid.NewGuid(); host.Connect(1); }
            Advance(.89f);
            byte[] receipt = (byte[])client.Latest.Clone(); host.ReceiveRequest(receipt, 1);
            FixtureScheduler.Tick(.01f);
            bool applies = resultDelay < 5f && retirement == "none";
            Check("late-receipt-preserves-arrival-" + label,
                first.healthHaver.Hits == (applies ? 1 : 0) && second.healthHaver.Hits == (applies && synergy ? 1 : 0)
                && source.Resets == (applies ? 1 : 0) && shot.Deaths == (applies ? 1 : 0));
            if (retirement == "none")
            {
                host.ReceiveRequest(request, 1); client.ReceiveResult(answer); host.ReceiveRequest(receipt, 1);
                Advance(2f);
                Check("late-receipt-retries-once-" + label,
                    first.healthHaver.Hits == (applies ? 1 : 0) && source.Resets == (applies ? 1 : 0)
                    && shot.Deaths == (applies ? 1 : 0) && client.Manager.PrimaryPlayer.Teleports == 1 && host.Executed == 1);
            }
        }
    }
    private static void FloorAndReadiness()
    {
        foreach (GlobalDungeonData.ValidTilesets tileset in new[] { GlobalDungeonData.ValidTilesets.CASTLEGEON, GlobalDungeonData.ValidTilesets.FORGEGEON, GlobalDungeonData.ValidTilesets.HELLGEON })
        {
            Reset(); Plugin host = Node(false); Plugin client = Node(true);
            host.Manager.Dungeon.tileIndices.tilesetId = tileset;
            TeleporterPrototypeItem database = Item(host.Manager.PrimaryPlayer); PickupObjectDatabase.Item = database;
            TeleporterPrototypeItem owned = Item(client.Manager.PrimaryPlayer);
            byte[] request = Use(client, owned, true, false);
            Random(.005f); FixtureEvents.Items.Clear(); host.ReceiveRequest(request, 1); byte[] answer = (byte[])host.Latest.Clone();
            bool next = tileset == GlobalDungeonData.ValidTilesets.CASTLEGEON;
            Check("floor-result-" + tileset, answer[27] == (next ? 3 : 1) && host.Manager.NextLoads == (next ? 1 : 0));
            Check("answer-before-loader-" + tileset, !next || FixtureEvents.Items.IndexOf("answer") < FixtureEvents.Items.IndexOf("load-next"));
            client.ReceiveResult(answer); client.ReceiveResult(answer); host.ReceiveRequest(request, 1);
            Check("floor-client-presentation-no-own-load-" + tileset, client.Manager.NextLoads == 0 && client.Manager.PrimaryPlayer.Teleports == 0
                && database.EffectCalls == (next ? 1 : 0) && owned.CurrentDamageCooldown == 80f && host.Manager.NextLoads == (next ? 1 : 0));
        }
        Reset(); Plugin authority = Node(false); Plugin receiver = Node(true);
        PickupObjectDatabase.Item = Item(authority.Manager.PrimaryPlayer); TeleporterPrototypeItem localItem = Item(receiver.Manager.PrimaryPlayer);
        byte[] use = Use(receiver, localItem, true, false); Random(.015f);
        authority.RefuseSend = true; authority.ReceiveRequest(use, 1);
        Check("wouldblock-record-kept", authority.AnswerCount == 1 && authority.Sent.Count == 0 && authority.EyeCreates == 1);
        authority.RefuseSend = false; authority.ReplayAnswers(); byte[] eye = (byte[])authority.Latest.Clone();
        receiver.ReceiveResult(eye);
        Check("eye-not-created-no-ack", receiver.Latest[4] == use[4] && receiver.Manager.PrimaryPlayer.Warps == 0 && localItem.CurrentDamageCooldown == 80f);
        receiver.Manager.Dungeon.data.rooms.Add(receiver.EyeRoom); receiver.ReceiveResult(eye);
        Check("eye-ready-applied-half-and-flag", receiver.Latest[6] == 1 && localItem.CurrentDamageCooldown == 40f && GameStatsManager.Instance.EyeFlags == 1);
        receiver.Activate(); FixtureScheduler.Tick(.25f);
        Check("eye-offset-native-warp", receiver.Manager.PrimaryPlayer.CenterPosition == new Vector2(112, 4) && receiver.Manager.PrimaryPlayer.Warps == 1);
        receiver.ReceiveResult(eye); FixtureScheduler.Tick(.25f);
        Check("eye-replay-no-second-warp", receiver.Manager.PrimaryPlayer.Warps == 1 && authority.EyeCreates == 1);
    }
    private static void NativeCooldown()
    {
        foreach (float multiplier in new[] { .5f, 1f, 2f })
        {
            Reset(); Plugin native = Node(false); native.Manager.Definition.enemyHealthMultiplier = multiplier;
            native.Manager.PrimaryPlayer.Synergy = true; TeleporterPrototypeItem item = Item(native.Manager.PrimaryPlayer);
            Random(.03f); item.FixtureUse(native.Manager.PrimaryPlayer);
            float expected = item.CurrentDamageCooldown;
            Reset(); Plugin host = Node(false); Plugin client = Node(true); client.Manager.Definition.enemyHealthMultiplier = multiplier;
            PickupObjectDatabase.Item = Item(host.Manager.PrimaryPlayer); TeleporterPrototypeItem owned = Item(client.Manager.PrimaryPlayer);
            byte[] request = Use(client, owned, true, false); Random(.03f); host.ReceiveRequest(request, 1); client.ReceiveResult(host.Latest);
            Check("native-cooldown-scaled-" + multiplier, owned.CurrentDamageCooldown == expected);
        }
        Reset(); Plugin node = Node(false); TeleporterPrototypeItem original = Item(node.Manager.PrimaryPlayer);
        node.sessionStarted = false; node.Manager.PrimaryPlayer.Synergy = true;
        Random(.03f); original.FixtureUse(node.Manager.PrimaryPlayer);
        Check("offline-native-fallback", original.CurrentDamageCooldown == 40f && node.Manager.PrimaryPlayer.Teleports == 1 && node.Pending == 0);
    }
    private static void EntryAndCanUse()
    {
        Reset(); Plugin client = Node(true); TeleporterPrototypeItem owned = Item(client.Manager.PrimaryPlayer);
        byte[] request = Use(client, owned, true, true);
        Check("prefix-owner-flags-no-local-rng", request[26] == 3 && client.Pending == 1 && UnityEngine.Random.ValueReads == 0
            && client.Manager.PrimaryPlayer.Teleports == 0);
        foreach (string condition in new[] { "minecart", "rat", "blocked", "hell-boss", "sealed-recent", "inescapable" })
        {
            Reset(); client = Node(true); owned = Item(client.Manager.PrimaryPlayer);
            PlayerController owner = client.Manager.PrimaryPlayer; RoomHandler room = owner.CurrentRoom;
            if (condition == "minecart") owner.IsInMinecart = true;
            if (condition == "rat") client.Manager.Dungeon.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.RATGEON;
            if (condition == "blocked") room.CompletelyPreventLeaving = true;
            if (condition == "hell-boss") { client.Manager.Dungeon.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.HELLGEON; room.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.BOSS; }
            if (condition == "sealed-recent") { room.IsSealed = true; owner.RealtimeEnteredCurrentRoom = 0f; }
            if (condition == "inescapable") room.Escapable = false;
            Check("native-client-canuse-" + condition, !owned.FixtureTryUse(owner) && client.Pending == 0 && client.Ordinal == 0 && UnityEngine.Random.ValueReads == 0);
        }
        Reset(); client = Node(true); owned = Item(client.Manager.PrimaryPlayer);
        owned.remainingDamageCooldown = 1f;
        Check("fixture-use-shell-cooldown", owned.CanBeUsed(client.Manager.PrimaryPlayer)
            && !owned.FixtureTryUse(client.Manager.PrimaryPlayer) && client.Pending == 0 && client.Ordinal == 0 && UnityEngine.Random.ValueReads == 0);
        Reset(); client = Node(true); owned = Item(client.Manager.PrimaryPlayer);
        client.Manager.PrimaryPlayer.CurrentRoom.IsSealed = true;
        Check("native-client-canuse-old-seal", owned.FixtureTryUse(client.Manager.PrimaryPlayer) && client.Pending == 1);
        Reset(); Plugin host = Node(false); TeleporterPrototypeItem hostItem = Item(host.Manager.PrimaryPlayer);
        host.Manager.PrimaryPlayer.Synergy = true; Random(.03f); hostItem.FixtureTryUse(host.Manager.PrimaryPlayer);
        Check("host-keeps-native-effect-and-cooldown", host.Pending == 0 && host.Manager.PrimaryPlayer.Teleports == 1 && hostItem.CurrentDamageCooldown == 40f);
    }
    private static void FlashAndEmpty()
    {
        Reset(); Plugin host = Node(false); Plugin client = Node(true); PickupObjectDatabase.Item = Item(host.Manager.PrimaryPlayer);
        TeleporterPrototypeItem owned = Item(client.Manager.PrimaryPlayer); byte[] request = Use(client, owned, true, false);
        byte[] flash = new byte[28]; Array.Copy(request, flash, 28); flash[4] = 0x5e; flash[5] = 1; flash[6] = 0; flash[25] = 1; flash[27] = 6;
        int before = client.Sent.Count; client.ReceiveResult(flash); client.ReceiveResult(flash);
        Check("flash-does-not-retire-pending", client.Pending == 1 && client.Uses == 1 && client.Sent.Count == before && owned.CurrentDamageCooldown == 80f);
        Check("flash-once-only-local-owner", Pixelator.Instance.WhiteFlashes == 1 && client.Manager.PrimaryPlayer.Teleports == 0);
        flash[25] = 2; client.ReceiveResult(flash); host.ReceiveResult(flash);
        Check("flash-foreign-and-host-noop", Pixelator.Instance.WhiteFlashes == 1);
        Reset(); host = Node(false); client = Node(true); host.Manager.Dungeon.data.rooms.RemoveRange(1, 4); ChestTeleporterItem.BossFoyer = null;
        PickupObjectDatabase.Item = Item(host.Manager.PrimaryPlayer); owned = Item(client.Manager.PrimaryPlayer);
        request = Use(client, owned, true, false); Random(.14f); host.ReceiveRequest(request, 1); client.ReceiveResult(host.Latest);
        Check("empty-result-half-client", owned.CurrentDamageCooldown == 40f && client.Uses == 0 && client.Manager.PrimaryPlayer.Teleports == 0);
    }
    private static void StaleNativeCooldown()
    {
        Reset(); Plugin node = Node(false); TeleporterPrototypeItem owned = Item(node.Manager.PrimaryPlayer);
        node.Manager.PrimaryPlayer.Synergy = true; Random(.03f); owned.FixtureUse(node.Manager.PrimaryPlayer);
        owned.remainingDamageCooldown = 0;
        node.IsClient = true; node.hosting = false; node.mySlot = 1;
        Random(.9f); owned.FixtureUse(node.Manager.PrimaryPlayer);
        Check("cooldown-hook-rejects-stale-native-modifier", owned.CurrentDamageCooldown == 80f && node.Pending == 1);
    }
    private static void NativeResetHook()
    {
        Reset(); Plugin client = Node(true); RoomHandler source = client.Manager.Dungeon.data.Entrance;
        source.enemies = true; source.EverHadEnemies = true;
        Projectile shot = new Projectile(); shot.transform.position = new Vector2(2, 2); StaticReferenceManager.Projectiles.Add(shot);
        client.Manager.PrimaryPlayer.EscapeRoom(PlayerController.EscapeSealedRoomStyle.TELEPORTER, true, client.Manager.Dungeon.data.rooms[1]);
        Advance(.66f);
        Check("client-native-reset-is-suppressed", source.Resets == 0 && shot.Deaths == 0);
    }
    private static void SelectionAndIdentity()
    {
        Reset(); Plugin host = Node(false); RoomHandler trap = host.Manager.Dungeon.data.rooms[1];
        trap.area.PrototypeRoomNormalSubcategory = PrototypeDungeonRoom.RoomNormalSubCategory.TRAP;
        host.Manager.Dungeon.data.rooms.RemoveRange(2, 3);
        RoomHandler reward = Room("reward", 40, false); reward.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.REWARD;
        host.Manager.Dungeon.data.rooms.Add(reward);
        TeleporterPrototypeItem item = Item(host.Manager.PrimaryPlayer); Random(.9f); item.FixtureUse(host.Manager.PrimaryPlayer);
        Random(.9f); RoomHandler target; host.Pick(item, host.Manager.Dungeon.data.Entrance, 0, out target);
        Check("ordinary-trap-skipped-reward-kept", target == reward && host.Manager.PrimaryPlayer.TeleportTarget == reward);
        host.Manager.Dungeon.data.rooms.Remove(reward); Random(.9f);
        byte result = host.Pick(item, host.Manager.Dungeon.data.Entrance, 0, out target);
        Check("ordinary-missing-does-not-gain-half", target == null && result == 1);
        Reset(); Plugin client = Node(true); item = Item(client.Manager.PrimaryPlayer);
        byte[] request = Use(client, item, false, false); uint ordinal = client.Ordinal;
        Check("foreign-owner-apply-does-not-move", client.Apply(item, new Vector2(20, 0), 2, ordinal, 0) && client.Manager.PrimaryPlayer.Teleports == 0 && client.Uses == 1);
        Dungeon world = client.Manager.Dungeon; client.Manager.Dungeon = null;
        Check("unready-world-does-not-consume", !client.Apply(item, new Vector2(20, 0), 1, ordinal, 0) && client.Uses == 1);
        client.Manager.Dungeon = world;
        Check("ready-retry-moves-once", client.Apply(item, new Vector2(20, 0), 1, ordinal, 0) && client.Manager.PrimaryPlayer.Teleports == 1 && client.Uses == 1);
        client.Apply(item, new Vector2(20, 0), 1, ordinal, 0);
        Check("direct-apply-replay-dedupes", client.Manager.PrimaryPlayer.Teleports == 1 && request[24] == 7);
    }
    public static int Main(string[] arguments)
    {
        var harmony = new Harmony("etgm.tests.teleporter1063");
        try
        {
            Plugin.Install(harmony);
            string control = arguments.Length == 0 ? "none" : arguments[0];
            Case("entry", EntryAndCanUse);
            if (control != "missing-prefix")
            {
                Case("thresholds", Thresholds); Case("special", SpecialCases); Case("metadata-retry", MetadataAndRetry);
                Case("world-delay", WorldAndDelay); Case("arrival-delay", ArrivalAndDelay);
                Case("same-room-async", SameRoomAndAsync);
                Case("receipt-identity", ReceiptIdentity);
                Case("confirmed-before-world-tick", ConfirmedBeforeWorldTick);
                Case("arrival-before-deadline-late-receipt", ArrivalBeforeDeadlineLateReceipt);
                Case("floor-readiness", FloorAndReadiness); Case("cooldown", NativeCooldown);
                Case("flash-empty", FlashAndEmpty); Case("cooldown-hook", StaleNativeCooldown); Case("native-reset-hook", NativeResetHook);
                Case("selection-identity", SelectionAndIdentity);
            }
        }
        catch (Exception error) { errors++; Console.WriteLine("ERROR install " + error); }
        finally { harmony.UnpatchSelf(); }
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " errors=" + errors + " nativeUnityExecution=false");
        return errors != 0 ? 2 : failures != 0 ? 1 : 0;
    }
}
