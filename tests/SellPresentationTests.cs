using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public partial class Object
    {
        public static int effects;
        public static Object Instantiate(Object prefab, Vector3 position, Quaternion rotation) { effects++; return new GameObject(); }
    }
    public partial class Component { public bool enabled = true; }
    public partial struct Vector3
    {
        public IntVector2 IntXY() { return new IntVector2((int)x, (int)y); }
        public Vector2 XY() { return new Vector2(x, y); }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public sealed class WaitForSeconds { public readonly float duration; public WaitForSeconds(float value) { duration = value; } }
    public struct Rect
    {
        private readonly Vector2 origin, size;
        public Rect(Vector2 start, Vector2 dimensions) { origin = start; size = dimensions; }
        public bool Contains(Vector2 point) { return point.x >= origin.x && point.x < origin.x + size.x && point.y >= origin.y && point.y < origin.y + size.y; }
    }
}
public partial struct IntVector2
{
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 operator +(IntVector2 first, IntVector2 second) { return new IntVector2(first.x + second.x, first.y + second.y); }
}
public static class GlobalDungeonData { public enum ValidTilesets { CASTLEGEON, CATACOMBGEON } }
namespace Dungeonator
{
    public sealed partial class DungeonData
    {
        private readonly Dictionary<IntVector2, CellData> cells = new Dictionary<IntVector2, CellData>();
        public CellData this[IntVector2 point] { get {
            CellData result;
            if (!cells.TryGetValue(point, out result)) { result = new CellData { type = cell.type, fallingPrevented = cell.fallingPrevented }; cells.Add(point, result); }
            return result;
        } }
    }
    public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId = GlobalDungeonData.ValidTilesets.CATACOMBGEON; }
    public sealed partial class Dungeon { public readonly TileIndices tileIndices = new TileIndices(); }
}
public class SpriteDefinition { public string name = "closed"; }
public class tk2dSprite : tk2dBaseSprite
{
    public readonly SpriteDefinition CurrentSprite = new SpriteDefinition();
    public void SetSprite(string name) { CurrentSprite.name = name; }
}
public partial class TalkDoerLite { public bool PreventInteraction, PreventCoopInteraction; public float playerApproachRadius = 3f; }
public partial class DungeonPlaceableBehaviour { public int GetWidth() { return 3; } public int GetHeight() { return 3; } }
public partial class SellCellController
{
    public readonly tk2dSprite CellTopSprite = new GameObject().Add<tk2dSprite>();
    public string ExplodedSellSpriteName = "open";
    public readonly GameObject SellExplosionVFX = new GameObject();
    private float m_timeHovering;
    public void FlightTick() { HandleFlightCollider(); }
    public void Disable() { OnDisable(); }
    public IEnumerator Open() { return HandleSellPitOpening(); }
}
public partial class PlayerController : UnityEngine.Object
{
    public bool IsFlying;
    public Vector2 CenterPosition = new Vector2(11, 11);
    public int falls;
    public void ForceFall() { falls++; }
}
public partial class GameManager
{
    public bool IsLoadingLevel;
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4554474D;
        private const int PacketSize = 24;
        private const byte ProtocolRevision = 255, MsgPickupSpawn = 0x51, MsgPickupRemove = 0x53, MsgPickupAck = 0x55, EnvironmentTriggered = 5;
        private const int PickupHeaderSize = 40, PickupStateMinimum = 31, MaxPickupStateBytes = 900, PickupSpawnLength = 71;
        private const int MaxPeers = 3;
        private const float PeerTimeout = 8f, PickupRetryInterval = 0.35f;
        private int myFloor = 1;
        private PeerHandle manualPeer;
        private bool sceneReady = true;
        private int removals;
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private readonly Dictionary<int, byte[]> pendingPickupSpawns = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pickupSpawnRetryAt = new Dictionary<int, float>();
        private readonly HashSet<int> pickupSpawnFailuresLogged = new HashSet<int>();
        private int pickupSpawnCursor;
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private sealed class EnvironmentState
        {
            public int id;
            public byte kind, lastStatus;
            public uint revision;
            public Vector2 position;
            public float hitPoints;
            public bool terminalTrigger;
        }
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static byte[] EncodePickupState(PickupState state) { byte[] bytes = new byte[31]; Array.Copy(BitConverter.GetBytes(state.pickupId), bytes, 4); return bytes; }
        private static PickupState DecodePickupState(byte[] packet, int offset, int length) { return new PickupState { pickupId = BitConverter.ToInt32(packet, offset) }; }
        private static Guid ReadParticipantId(byte[] packet, int offset) { byte[] bytes = new byte[16]; Array.Copy(packet, offset, bytes, 0, 16); return new Guid(bytes); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private bool EnvironmentReplayAllowed() { return sceneReady; }
        private static int EnvironmentId(byte kind, Component component) { return 160000 + (int)component.transform.position.x * 100 + (int)component.transform.position.y; }
        private void LogBoth(string message) { Console.WriteLine(message); }
        private bool PersistClientRecovery() { return true; }
        private NetPickup CreatePedestalPickup(int id, PickupState state, Vector2 position, Guid owner, byte variant, RewardPedestal native) { return null; }
        private void RemovePendingRetract(int id) { }
        private void UnregisterPickup(NetPickup entry, bool keep)
        {
            netPickupsById.Remove(entry.netId);
            netPickupsByObject.Remove(entry.groundObjectId);
            retiredPickupObjects.Add(entry.groundObjectId);
        }
        private void EnqueueDeferredPickupOutcome(int id, PickupOutcome outcome)
        {
            if (outcome.localPickup != null) UnityEngine.Object.Destroy(outcome.localPickup.GetComponentInParent<DebrisObject>().gameObject);
            completedPickupGrants.Add(id);
            removals++;
        }
        private void PublishEnvironmentState(EnvironmentState state, byte status)
        {
            state.lastStatus = status;
            byte[] packet = new byte[40];
            packet[7] = ProtocolRevision;
            packet[24] = status;
            packet[25] = state.kind;
            Array.Copy(BitConverter.GetBytes(state.id), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(state.revision), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(state.position.x), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(state.position.y), 0, packet, 20, 4);
            Array.Copy(BitConverter.GetBytes(state.hitPoints), 0, packet, 28, 4);
            if (state.kind == EnvironmentSellPit) SendSellPitSnapshot(state, packet);
            else sent.Add(packet);
        }
        private static EtgMultiplayerPlugin Endpoint(bool client)
        {
            EtgMultiplayerPlugin plugin = NewHost(CellType.FLOOR, false);
            plugin.IsClient = client;
            Seller.transform.position = new Vector3(10, 10, 0);
            Seller.ConfigureOnPlacement(new RoomHandler());
            UnityEngine.Object.effects = 0;
            Time.frameCount = 0;
            Time.unscaledTime = 0f;
            return plugin;
        }
        private static byte[] Latest(EtgMultiplayerPlugin plugin) { return plugin.sent[plugin.sent.Count - 1]; }
        private static byte[] LastType(EtgMultiplayerPlugin plugin, byte type)
        {
            for (int index = plugin.sent.Count - 1; index >= 0; index--) if (plugin.sent[index][4] == type) return plugin.sent[index];
            return null;
        }
        private static void Tick(EtgMultiplayerPlugin plugin)
        {
            Instance = plugin;
            Time.frameCount++;
            Time.unscaledTime += 0.4f;
            plugin.TickSellPresentation();
        }
        private static void RunSellFeedback()
        {
            foreach (bool terminalFirst in new[] { false, true })
            foreach (string audience in new[] { "seller", "observer", "shared" })
            {
                EtgMultiplayerPlugin client = Endpoint(true);
                SellCellController clientSeller = Seller;
                GameManager clientManager = GameManager.Instance;
                EtgMultiplayerPlugin host = Endpoint(false);
                Peer peer = host.peers[new PeerHandle()];
                peer.participantId = audience == "seller" ? client.participantId : Guid.NewGuid();
                NetPickup original;
                if (audience == "shared")
                {
                    original = host.CreateOwnedSharedPickup(73, new PickupState(), new Vector2(11, 11), Guid.Empty);
                    Seller.AttemptSellItem(original.pickup);
                }
                else
                {
                    byte[] request = BuildPickupMessage(0x50, 1, new PickupState(), new Vector2(11, 11), Guid.NewGuid(), 0);
                    Array.Copy(BitConverter.GetBytes((ushort)host.hostFloorCounter), 0, request, 5, 2);
                    host.HandlePickupDrop(request, new PeerHandle());
                    original = host.lastCreated;
                    Check(original != null && original.owner == peer.participantId,
                        "feedback sale owner comes from actual dropping peer");
                }
                int id = original.netId;
                byte[] first = host.sellPickupPresentations[id].firstPacket;
                Check(Seller.SellPitDweller.events == 0, "native feedback waits for sale completion");
                Seller.Drain();
                Tick(host);
                byte[] terminal = LastType(host, MsgPickupRemove);
                Check(Seller.SellPitDweller.events == 1 && Seller.SellPitDweller.lastEvent == "playerSoldSomething"
                    && Seller.Sold == 1 && LootEngine.calls == 1,
                    "native host sale retains one feedback and one settlement");

                Instance = client;
                GameManager.Instance = clientManager;
                GameObject.sellObject = clientSeller.gameObject;
                LootEngine.calls = LootEngine.currency = 0;
                if (terminalFirst)
                {
                    client.HandlePickupRemove(terminal);
                    client.HandlePickupRemove(terminal);
                    Tick(client);
                    Check(clientSeller.SellPitDweller.events == 0 && client.removals == 0,
                        "feedback waits for missing sale begin");
                }
                client.HandleSellPickup(first);
                client.HandleSellPickup(first);
                if (!terminalFirst)
                {
                    Tick(client);
                    Tick(client);
                    Check(clientSeller.SellPitDweller.events == 0 && client.removals == 0,
                        "feedback waits for authoritative terminal");
                    client.HandlePickupRemove(terminal);
                    client.HandlePickupRemove(terminal);
                }
                Check(clientSeller.SellPitDweller.events == 0, "feedback waits for shrink completion");
                Tick(client);
                Tick(client);
                int expected = audience == "seller" ? 1 : 0;
                Check(clientSeller.SellPitDweller.events == expected
                    && (expected == 0 || clientSeller.SellPitDweller.lastEvent == "playerSoldSomething"),
                    "feedback targets only actual local seller " + audience + "/" + terminalFirst);
                Check(client.completedPickupGrants.Contains(id) && client.removals == 1
                    && clientSeller.Sold == 0 && clientSeller.Pending == 0 && LootEngine.calls == 0
                    && LootEngine.currency == 0 && client.grants == 0,
                    "feedback does not replay native sale or currency " + audience);
                client.HandlePickupRemove(terminal);
                client.completedPickupGrants.Remove(id);
                client.HandlePickupRemove(terminal);
                client.completedPickupGrants.Add(id);
                client.HandleSellPickup(first);
                Tick(client);
                Check(clientSeller.SellPitDweller.events == expected && client.removals == 1,
                    "feedback duplicates stop at completed and pending outcomes " + audience);

                if (audience != "seller") continue;
                client = Endpoint(true);
                client.myFloor = 2;
                client.HandlePickupRemove(terminal);
                Check(Seller.SellPitDweller.events == 0 && client.removals == 1,
                    "old floor sale terminal has no feedback");
                client = Endpoint(true);
                byte[] ordinary = (byte[])terminal.Clone();
                ordinary[23] = 0;
                client.HandlePickupRemove(ordinary);
                Check(Seller.SellPitDweller.events == 0 && client.removals == 1,
                    "ordinary removal and reconnect terminal have no feedback");
            }
        }
        private static int RunSellPresentation()
        {
            Harmony harmony = new Harmony("etgm.sell.presentation.fixture");
            EtgMultiplayerPlugin host = Endpoint(false);
            host.InstallSellPresentationHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(SellCellController), "AttemptSellItem"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SellCellAttemptSellPrefix"));
            Guid owner = Guid.NewGuid();
            NetPickup original = host.CreateOwnedSharedPickup(73, new PickupState(), new Vector2(11, 11), owner);
            Seller.AttemptSellItem(original.pickup);
            Check(host.sent.Count == 1 && original.pickup.IsBeingSold, "native sell start publishes exact pickup");
            Check(original.debris.gameObject.activeInHierarchy && original.owner == owner
                && !RoomHandler.unassignedInteractableObjects.Contains(original.pickup as IPlayerInteractable),
                "host sees private client sale without publication or interaction");
            byte[] first = Latest(host);
            Check(IsCompleteSellPickupPacket(first), "sale wire accepts native first step");
            Check(ReadParticipantId(first, 24) == owner && BitConverter.ToInt32(first, 8) == 73,
                "sale preserves private owner and netId");
            Seller.Step();
            host.TickSellPresentation();
            byte[] second = host.sellPickupPresentations[73].packet;
            Check(BitConverter.ToUInt32(second, second.Length - 8) > 1 && BitConverter.ToSingle(second, second.Length - 4) < BitConverter.ToSingle(first, first.Length - 4),
                "host captures native shrink progression");
            Seller.Drain();
            host.TickSellPresentation();
            Check(LootEngine.calls == 1 && host.removals == 1 && host.pickupOutcomes[73].slot == 255,
                "host alone settles currency and publishes ordinary pickup terminal");
            byte[] terminal = LastType(host, MsgPickupRemove);
            Check(terminal[23] == 1 && BitConverter.ToUInt16(terminal, 5) == 1 && IsCompletePickupStatePacket(terminal),
                "sale terminal sender preserves floor marker and passes pickup public shape");
            byte[] invalidTerminal = (byte[])terminal.Clone();
            invalidTerminal[22] = 1;
            Check(!IsCompletePickupStatePacket(invalidTerminal), "sale terminal marker cannot label a pickup grant");
            host.TickSellPresentation();
            Check(host.removals == 1 && host.sellPickupPresentations[73].firstPacket == first, "sale terminal preserves unacknowledged first frame");

            EtgMultiplayerPlugin client = Endpoint(true);
            client.sceneReady = false;
            client.HandleSellPickup(first);
            Check(client.creations == 0 && client.sellPickupPresentations.Count == 1, "sale waits for scene before pickup spawn");
            client.HandleSellPickup(second);
            client.sceneReady = true;
            client.TickSellPresentation();
            Tick(client);
            NetPickup shown = client.netPickupsById[73];
            Check(shown.owner == owner && shown.pickup.IsBeingSold && shown.debris.gameObject.activeInHierarchy,
                "private foreign sale is visible without changing ownership");
            Check(!shown.debris.enabled && !RoomHandler.unassignedInteractableObjects.Contains(shown.pickup as IPlayerInteractable),
                "sale presentation disables debris motion and interaction");
            float latestScale = shown.pickup.transform.localScale.x;
            Vector2 latestPosition = shown.pickup.transform.position;
            client.HandleSellPickup(first);
            Check(shown.pickup.transform.localScale.x == latestScale && client.sellPickupPresentations[73].revision > 1,
                "duplicate and reordered samples do not rewind");
            client.HandleSellPickup(second);
            Check(client.creations == 1 && shown.pickup.transform.localScale.x == latestScale, "duplicate samples do not respawn");
            shown.position = new Vector2(5, 5);
            AlignSharedPickup(shown);
            Check(((Vector2)shown.pickup.transform.position - latestPosition).sqrMagnitude == 0, "late ordinary spawn alignment cannot move selling pickup");
            Seller.AttemptSellItem(shown.pickup);
            Seller.Drain();
            Check(LootEngine.calls == 0 && Seller.Sold == 0 && client.grants == 0, "client presentation never settles sale");
            client.pickupOutcomes.Add(73, new PickupOutcome { slot = 255 });
            client.TickSellPresentation();
            client.HandleSellPickup(first);
            Check(client.sellPickupPresentations.Count == 0 && client.creations == 1, "terminal prevents stale sale resurrection");
            client = Endpoint(true);
            client.completedPickupGrants.Add(73);
            client.HandleSellPickup(first);
            Check(client.creations == 0 && client.sellPickupPresentations.Count == 0, "terminal before first sale prevents materialization");
            client = Endpoint(true);
            client.myFloor = 2;
            client.HandlePickupRemove(terminal);
            Check(client.completedPickupGrants.Contains(73) && client.sellPickupRemovals.Count == 0 && client.creations == 0,
                "previous floor sale terminal retires without waiting for floor scoped begin");
            client = Endpoint(true);
            NetPickup preexisting = client.CreateOwnedSharedPickup(73, new PickupState(), new Vector2(11, 11), owner);
            client.HandleSellPickup(first);
            Check(client.creations == 1 && ReferenceEquals(preexisting, client.netPickupsById[73]), "spawn before sale reuses same pickup instance");
            client.ClearSellPresentation();
            Check(client.sellPickupPresentations.Count == 0 && client.sellPitApplied.Count == 0, "floor teardown clears sale presentation state");
            byte[] invalid = (byte[])first.Clone();
            Array.Copy(BitConverter.GetBytes(float.NaN), 0, invalid, invalid.Length - 4, 4);
            Check(!IsCompleteSellPickupPacket(invalid), "non-finite scale rejected at ingress");
            Check(!IsCompleteSellPickupPacket(new byte[first.Length - 1]), "truncated sale packet rejected");

            host = Endpoint(false);
            SellCellController hostSeller = Seller;
            IEnumerator opening = hostSeller.Open();
            Check(opening.MoveNext() && opening.Current is WaitForSeconds && ((WaitForSeconds)opening.Current).duration == 3f,
                "host native opening keeps three second wait");
            int pitId = EnvironmentId(EnvironmentSellPit, hostSeller);
            byte[] phaseOne = host.sellPitDeliveries[pitId].stages[0];
            Check(BitConverter.ToSingle(phaseOne, 28) == 1 && hostSeller.m_isExploded && hostSeller.SellPitDweller.PreventInteraction,
                "native pending phase publishes flight and interaction state");
            Check(opening.MoveNext() && UnityEngine.Object.effects == 1 && GameManager.Instance.Dungeon.data[11, 10].fallingPrevented,
                "native blast precedes actual hole");
            byte[] phaseTwo = host.sellPitDeliveries[pitId].stages[1];
            Check(!opening.MoveNext() && !GameManager.Instance.Dungeon.data[11, 10].fallingPrevented, "native terminal opens protected cells");
            byte[] phaseThree = host.sellPitDeliveries[pitId].stages[2];
            Check(BitConverter.ToSingle(phaseTwo, 28) == 2 && BitConverter.ToSingle(phaseThree, 28) == 3,
                "host publishes actual blast and terminal phases");
            int phaseCount = host.sent.Count;
            hostSeller.Disable();
            Check(host.sent.Count == phaseCount, "native disable after terminal does not duplicate revision");

            client = Endpoint(true);
            client.HandleSellPitState(phaseOne);
            Check(Seller.m_isExploded && Seller.SellPitDweller.PreventInteraction && Seller.SellPitDweller.PreventCoopInteraction
                && Seller.SellPitDweller.playerApproachRadius == -1f, "client pending phase restores native flight and NPC state");
            Seller.Disable();
            Check(GameManager.Instance.Dungeon.data[11, 10].fallingPrevented && Seller.CellTopSprite.CurrentSprite.name != Seller.ExplodedSellSpriteName,
                "client disable cannot prematurely open protected pit");
            GameManager.Instance.PrimaryPlayer.IsFlying = true;
            for (int tick = 0; tick < 9; tick++) Seller.FlightTick();
            Check(GameManager.Instance.PrimaryPlayer.falls == 1, "native flight collider forces local flyer to fall after threshold");
            client.HandleSellPitState(phaseTwo);
            client.HandleSellPitState(phaseTwo);
            Check(UnityEngine.Object.effects == 1 && GameManager.Instance.Dungeon.data[11, 10].fallingPrevented,
                "client blast plays once without opening early");
            client.HandleSellPitState(phaseThree);
            bool cellsOpen = true;
            for (int horizontal = 11; horizontal < 13; horizontal++)
                for (int vertical = 10; vertical < 13; vertical++)
                    cellsOpen &= GameManager.Instance.Dungeon.data[horizontal, vertical].type == CellType.PIT
                        && !GameManager.Instance.Dungeon.data[horizontal, vertical].fallingPrevented;
            Check(cellsOpen && Seller.CellTopSprite.CurrentSprite.name == Seller.ExplodedSellSpriteName,
                "client terminal changes real pit cells and cover sprite");
            Check(GameManager.Instance.Dungeon.data[10, 10].type == CellType.FLOOR, "pit replay preserves surrounding cells");
            client.HandleSellPitState(phaseOne);
            Check(!GameManager.Instance.Dungeon.data[11, 10].fallingPrevented && UnityEngine.Object.effects == 1,
                "late pending phase cannot regress terminal or repeat blast");
            client = Endpoint(true);
            GameObject target = GameObject.sellObject;
            GameObject.sellObject = null;
            client.HandleSellPitState(phaseThree);
            Check(!client.environmentStates[BitConverter.ToInt32(phaseThree, 8)].terminalTrigger, "missing seller keeps terminal pending");
            GameObject.sellObject = target;
            client.ApplySellPitState(client.environmentStates[BitConverter.ToInt32(phaseThree, 8)]);
            Check(!GameManager.Instance.Dungeon.data[11, 10].fallingPrevented && UnityEngine.Object.effects == 1,
                "delayed live terminal restores physical pit and plays missed blast");
            client.HandleSellPitState(phaseTwo);
            client.ApplySellPitState(client.environmentStates[BitConverter.ToInt32(phaseThree, 8)]);
            Check(UnityEngine.Object.effects == 1, "replayed terminal and late second phase never repeat blast");
            client.ClearSellPresentation();
            Check(client.sellPitApplied.Count == 0, "floor reset retires pit presentation markers");
            host = Endpoint(false);
            GameManager.Instance.Dungeon.tileIndices.tilesetId = GlobalDungeonData.ValidTilesets.CASTLEGEON;
            Check(!Seller.Open().MoveNext() && host.sent.Count == 0, "non-catacomb native opening emits no false terminal");
            host = Endpoint(false);
            opening = Seller.Open();
            opening.MoveNext();
            Seller.Disable();
            Check(host.sellPitDeliveries[EnvironmentId(EnvironmentSellPit, Seller)].stages.Count == 2
                && !GameManager.Instance.Dungeon.data[11, 10].fallingPrevented,
                "host native disable publishes actual interrupted opening terminal");

            client = Endpoint(true);
            client.pendingPickupSpawns.Add(73, BuildPickupMessage(MsgPickupSpawn, 73, new PickupState(), new Vector2(11, 11), client.participantId, 0));
            client.pickupSpawnRetryAt.Add(73, 0f);
            client.HandlePickupRemove(terminal);
            client.DrainPendingPickupSpawns();
            Check(client.pendingPickupSpawns.Count == 0 && client.pickupSpawnRetryAt.Count == 0 && client.creations == 0,
                "terminal before begin retires already queued spawn before real drain");
            Check(client.sellPickupRemovals.ContainsKey(73) && !client.pickupOutcomes.ContainsKey(73)
                && client.removals == 0 && client.creations == 0, "UDP terminal before begin waits without retiring or spawning");
            client.HandleSellPickup(second);
            Check(client.creations == 0, "latest pose cannot replace missing reliable begin");
            client.HandleSellPickup(first);
            NetPickup delayed;
            client.netPickupsById.TryGetValue(73, out delayed);
            Check(delayed != null && delayed.pickup.IsBeingSold && delayed.debris.gameObject.activeInHierarchy && client.removals == 0,
                "retried begin materializes locked sale before terminal");
            Check(LastType(client, MsgSellControl) == null, "begin ACK waits for presentation frame");
            Tick(client);
            Check(LastType(client, MsgSellControl) != null && client.completedPickupGrants.Contains(73)
                && (delayed == null || delayed.pickup == null) && client.removals == 1 && LootEngine.calls == 0 && client.grants == 0,
                "UDP terminal completes after presentation without sale settlement");
            int created = client.creations;
            client.HandleSellPickup(first);
            client.HandlePickupRemove(terminal);
            Check(client.creations == created && client.removals == 1, "duplicate begin and terminal never resurrect pickup");
            byte[] beginAck = LastType(client, MsgSellControl);
            Check(IsCompleteSellControlPacket(beginAck), "sale begin ACK shape is valid");

            EtgMultiplayerPlugin retryHost = Endpoint(false);
            NetPickup retryDrop = retryHost.CreateOwnedSharedPickup(73, new PickupState(), new Vector2(11, 11), owner);
            Seller.AttemptSellItem(retryDrop.pickup);
            byte[] retryFirst = retryHost.sellPickupPresentations[73].firstPacket;
            Seller.Drain();
            Tick(retryHost);
            retryHost.sent.Clear();
            Tick(retryHost);
            Check(retryHost.sent.Contains(retryFirst) && retryHost.removals == 1,
                "UDP dropped begin retries after successful native sale terminal");
            if (IsCompleteSellControlPacket(beginAck)) retryHost.HandleSellControl(beginAck, new PeerHandle());
            retryHost.sent.Clear();
            Tick(retryHost);
            Check(!retryHost.sent.Contains(retryFirst), "begin ACK stops only matching connection retries");
            Peer reconnected = retryHost.peers[new PeerHandle()];
            reconnected.originBinding++;
            retryHost.sent.Clear();
            retryHost.SendPickupOutcomePacket(retryHost.pickupOutcomes[73].packet, reconnected);
            Check(Latest(retryHost)[23] == 0, "same participant new binding receives terminal without old sale replay");
            Tick(retryHost);
            Check(!retryHost.sent.Contains(retryFirst), "new binding does not inherit old sale audience");

            host = Endpoint(false);
            opening = Seller.Open();
            opening.MoveNext(); opening.MoveNext(); opening.MoveNext();
            pitId = EnvironmentId(EnvironmentSellPit, Seller);
            SellPitDelivery delivery = host.sellPitDeliveries[pitId];
            phaseOne = delivery.stages[0]; phaseTwo = delivery.stages[1]; phaseThree = delivery.stages[2];
            Check(host.sent.Count == 0, "current pit audience cannot receive terminal snapshot before reliable stages");
            Tick(host);
            Check(Latest(host) == phaseOne, "pit sender starts with unacknowledged first stage");
            client = Endpoint(true);
            client.HandleSellControl(phaseThree, new PeerHandle());
            Tick(client);
            Check(GameManager.Instance.Dungeon.data[11, 10].fallingPrevented && UnityEngine.Object.effects == 0,
                "phase three arriving first waits for authoritative earlier stages");
            client.HandleSellControl(phaseOne, new PeerHandle());
            Tick(client); Tick(client);
            byte[] stageAck = LastType(client, MsgSellControl);
            Check(IsCompleteSellControlPacket(stageAck) && BitConverter.ToUInt32(stageAck, 12) == 1,
                "pit first stage acknowledged after application");
            if (IsCompleteSellControlPacket(stageAck)) host.HandleSellControl(stageAck, new PeerHandle());
            host.sent.Clear(); Tick(host); Tick(host);
            Check(host.sent.Count == 2 && host.sent[0] == phaseTwo && host.sent[1] == phaseTwo,
                "UDP missing explosion stage retries instead of advancing to terminal");
            client.HandleSellControl(phaseTwo, new PeerHandle());
            Tick(client);
            Check(UnityEngine.Object.effects == 1 && GameManager.Instance.Dungeon.data[11, 10].fallingPrevented,
                "recovered explosion is displayed before buffered terminal");
            client.HandleSellControl(phaseTwo, new PeerHandle());
            Tick(client); Tick(client);
            Check(UnityEngine.Object.effects == 1 && !GameManager.Instance.Dungeon.data[11, 10].fallingPrevented,
                "ordered stages open physical pit once after explosion interval");
            byte[] terminalAck = LastType(client, MsgSellControl);
            Check(IsCompleteSellControlPacket(terminalAck) && BitConverter.ToUInt32(terminalAck, 12) == 3,
                "pit terminal sender ACK passes public shape after application");
            if (IsCompleteSellControlPacket(terminalAck)) host.HandleSellControl(terminalAck, new PeerHandle());
            host.sent.Clear(); Tick(host);
            Check(host.sent.Count == 0 && delivery.acknowledged[1] == 3,
                "cumulative terminal ACK releases stages after intermediate ACK loss");
            Peer pitPeer = host.peers[new PeerHandle()];
            pitPeer.originBinding++;
            host.sent.Clear(); Tick(host);
            Check(host.sent.Count == 0, "same participant new binding does not replay historical explosion");
            host.PublishEnvironmentState(host.environmentStates[pitId], EnvironmentTriggered);
            byte[] reconnectState = host.sent.Count > 0 ? Latest(host) : null;
            Check(reconnectState != null, "new binding receives pit terminal despite old participant acknowledgement");
            client = Endpoint(true);
            if (reconnectState != null) client.HandleSellPitState(reconnectState);
            Check(UnityEngine.Object.effects == 0 && !GameManager.Instance.Dungeon.data[11, 10].fallingPrevented,
                "reconnected participant restores physical terminal without old explosion");
            host.ClearSellPresentation();
            Check(host.sellPitDeliveries.Count == 0 && host.sellPickupRemovals.Count == 0,
                "floor teardown releases reliable sale and pit state");
            RunSellFeedback();
            Console.WriteLine("SELL-PRESENTATION checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
