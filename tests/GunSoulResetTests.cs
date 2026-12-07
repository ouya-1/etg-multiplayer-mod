using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Linq;
using HarmonyLib;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; } }
    public struct Vector3 { public float x, y, z; public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; } }
    public struct Color { }
    public class Transform { public Vector3 position; public Transform parent; }
    public class GameObject
    {
        public Transform transform = new Transform();
        public readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public T GetComponent<T>() where T : class { object value; return components.TryGetValue(typeof(T), out value) ? value as T : null; }
        public T[] GetInterfacesInChildren<T>() { return new T[0]; }
    }
    public static class Time { public static float unscaledTime; }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
    public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
    public override int GetHashCode() { return x * 397 ^ y; }
}
public enum PlayerInputState { NoInput, AllInput }
public enum PlayableCharacters { Marine, Pilot, Robot }
public interface IPlayerInteractable { }
public class SpeculativeRigidbody { public int resets; public void Reinitialize() { resets++; } }
public class PickupObject { }
public class PassiveItem : PickupObject { }
public class DebrisObject { }
public class ExtraLifeItem
{
    public static GameObject LastActivatedBonfire;
    private void Update() { }
}
public class AIActor { public GameObject gameObject = new GameObject(); }
public class HealthHaver
{
    public float health, maximum = 6, cursed = float.MaxValue;
    public float Armor { get; set; }
    public bool IsVulnerable;
    public bool IsDead { get { return health <= 0 && Armor <= 0; } }
    public float CursedMaximum { get { return cursed; } set { cursed = value; health = Math.Min(health, value); } }
    public void FullHeal() { health = Math.Min(maximum, cursed); }
}
public class KnockbackDoer { public int invulnerabilities; public void TriggerTemporaryKnockbackInvulnerability(float seconds) { invulnerabilities++; } }
public class PlayerController
{
    public Transform transform = new Transform();
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
    public RoomHandler CurrentRoom;
    public PlayerInputState CurrentInputState { get; set; }
    public PlayableCharacters characterIdentity;
    public bool IsOnFire, IsDarkSoulsHollow, IsGhost, returnTeleporter = true;
    public float CurrentFireMeterValue, CurrentPoisonMeterValue, CurrentCurseMeterValue, CurrentDrainMeterValue;
    public int piles, nativeRevives, fallSpawns, money = 71, pileMoney;
    public int GetInstanceID() { return 1; }
    public void TriggerDarkSoulsReset(bool dropItems, int cursedHealthMaximum) { }
    public void DropPileOfSouls() { piles++; pileMoney = money; money = 0; }
    public void HandleDarkSoulsHollowTransition() { IsDarkSoulsHollow = true; }
    private void ContinueDarkSoulResetCoop()
    {
        nativeRevives++;
        IsGhost = false;
        healthHaver.FullHeal();
        if (characterIdentity == PlayableCharacters.Robot) healthHaver.Armor = 6;
        EtgMultiplayer.EtgMultiplayerPlugin.CookieRevivalOtherPlayer(GameManager.Instance, this);
        EtgMultiplayer.EtgMultiplayerPlugin.CookieRevivalPlayerUI(GameUIRoot.Instance, this);
        returnTeleporter = false;
        knockbackDoer.TriggerTemporaryKnockbackInvulnerability(1f);
        GameManager.Instance.Dungeon.DarkSoulsReset(this, false, 1);
    }
    public void DoInitialFallSpawn(float delay) { fallSpawns++; CurrentInputState = PlayerInputState.NoInput; }
    private IEnumerator HandleFallSpawn(float delay) { DoInitialFallSpawn(delay); yield break; }
    public void StartCoroutine(IEnumerator routine) { while (routine.MoveNext()) { } ((IDisposable)routine).Dispose(); }
}
public static class AkSoundEngine { public static uint PostEvent(string name, GameObject target) { return 0; } }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon;
    public GameObject gameObject = new GameObject();
    public bool IsPaused, PreventPausing;
    public void PauseRaw(bool preventUnpausing) { IsPaused = true; PreventPausing = preventUnpausing; }
    public void ForceUnpause() { IsPaused = false; }
    public PlayerController GetOtherPlayer(PlayerController player) { return null; }
}
public class Pixelator
{
    public static Pixelator Instance { get; set; }
    public int black, reveal;
    public void FadeToBlack(float duration, bool reverse = false, float holdTime = 0f) { if (reverse) reveal++; else black++; }
    public float ProcessOcclusionChange(IntVector2 point, float visibility, RoomHandler room, bool floodFill) { return 0; }
}
public class dfPanel { public bool IsVisible; }
public class FixtureUi
{
    public bool temporarilyPreventVisible;
    public dfPanel panel = new dfPanel();
    public T GetComponent<T>() where T : class { return panel as T; }
    public void ToggleRenderers(bool visible) { }
}
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public FixtureUi[] ammoControllers = { new FixtureUi() }, itemControllers = { new FixtureUi() };
    public void ReenableCoopPlayerUI(PlayerController player) { }
}
public class PathMover { public SerializedPath Path; public int PathStartNode; public RoomHandler RoomHandler; }
public class SerializedPath { }
public class RoomEventTriggerArea { public int added; public void AddGameObject(GameObject value) { added++; } }
public class PrototypePlacedObjectData
{
    public DungeonPlaceable placeableContents;
    public DungeonPlaceableBehaviour nonenemyBehaviour;
    public List<int> linkedTriggerAreaIDs;
    public int assignedPathIDx = -1, assignedPathStartNode;
}
public class PrototypeRoomObjectLayer { public List<PrototypePlacedObjectData> placedObjects = new List<PrototypePlacedObjectData>(); }
public class RuntimePrototypeRoomData
{
    public List<PrototypePlacedObjectData> placedObjects = new List<PrototypePlacedObjectData>();
    public List<PrototypeRoomObjectLayer> additionalObjectLayers = new List<PrototypeRoomObjectLayer>();
    public List<SerializedPath> paths = new List<SerializedPath>();
}
public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, CONNECTOR, SPECIAL, BOSS } }
public class DungeonPlaceableBehaviour
{
    public bool actor;
    public int spawns;
    public GameObject last;
    public T GetComponent<T>() where T : class { return actor ? new AIActor() as T : null; }
    public GameObject InstantiateObject(RoomHandler room, IntVector2 location, bool deferConfiguration = false)
    {
        spawns++;
        last = new GameObject { transform = new Transform { position = new Vector3(location.x, location.y, -0.1f) } };
        if (actor) last.components[typeof(AIActor)] = new AIActor();
        last.components[typeof(SpeculativeRigidbody)] = new SpeculativeRigidbody();
        return last;
    }
    public GameObject InstantiateObjectOnlyActors(RoomHandler room, IntVector2 location, bool deferConfiguration = false)
    { return InstantiateObject(room, location, deferConfiguration); }
}
public static class DungeonPlaceableUtility
{
    public static GameObject InstantiateDungeonPlaceableOnlyActors(GameObject prefab, RoomHandler room, IntVector2 location, bool defer)
    { return prefab.GetComponent<DungeonPlaceableBehaviour>().InstantiateObjectOnlyActors(room, location, defer); }
}
namespace Dungeonator
{
    public class DungeonPlaceableVariant { public GameObject GetOrLoadPlaceableObject; }
    public class DungeonPlaceable
    {
        public List<DungeonPlaceableVariant> variantTiers = new List<DungeonPlaceableVariant>();
        public GameObject InstantiateObject(RoomHandler room, IntVector2 location, bool onlyActors, bool defer)
        { int selected; return InstantiateObject(room, location, out selected, -1, onlyActors, defer); }
        public GameObject InstantiateObject(RoomHandler room, IntVector2 location, out int selected, int forced, bool onlyActors, bool defer)
        { selected = 0; return variantTiers[0].GetOrLoadPlaceableObject.GetComponent<DungeonPlaceableBehaviour>().InstantiateObject(room, location, defer); }
    }
    public class CellArea
    {
        public IntVector2 basePosition;
        public RuntimePrototypeRoomData runtimePrototypeData = new RuntimePrototypeRoomData();
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
        public bool IsProceduralRoom;
    }
    public class CellData { }
    public class RoomHandler
    {
        public enum VisibilityStatus { OBSCURED, VISITED, CURRENT, REOBSCURED }
        public CellArea area = new CellArea();
        public VisibilityStatus visibility = VisibilityStatus.VISITED;
        public List<RoomHandler> DarkSoulsRoomResetDependencies;
        private bool m_hasGivenReward;
        private List<AIActor> activeEnemies = new List<AIActor>();
        private List<PrototypeRoomObjectLayer> remainingReinforcementLayers = new List<PrototypeRoomObjectLayer>();
        private Dictionary<int, RoomEventTriggerArea> eventTriggerMap = new Dictionary<int, RoomEventTriggerArea>();
        public Transform hierarchyParent = new Transform();
        public bool PreventStandardRoomReward;
        public int resets, closed, npcResets, randomReads, unsealed, fieldApplications, killed;
        public IntVector2 GetCenteredVisibleClearSpot(int width, int height) { return new IntVector2(area.basePosition.x + 1, area.basePosition.y + 1); }
        public void RegisterInteractable(IPlayerInteractable value) { }
        public void HandleFields(PrototypePlacedObjectData placed, GameObject created) { fieldApplications++; }
        public void SetReward(bool value) { m_hasGivenReward = value; }
        public bool Reward() { return m_hasGivenReward; }
        public void AddEnemy(AIActor actor) { activeEnemies.Add(actor); }
        public void ResetPredefinedRoomLikeDarkSouls()
        {
            if (EtgMultiplayer.EtgMultiplayerPlugin.GunSoulRoomShouldReset(this))
            {
                resets++; npcResets++; closed++;
                if (EtgMultiplayer.EtgMultiplayerPlugin.ClientRoomMutationGuard()) unsealed++;
                List<AIActor> actors = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulRoomEnemies(this);
                if (actors != null) { killed += actors.Count; actors.Clear(); }
                visibility = VisibilityStatus.REOBSCURED;
                PreventStandardRoomReward = true;
                if (!EtgMultiplayer.EtgMultiplayerPlugin.GunSoulReplayPlacement(this))
                {
                    randomReads++;
                    foreach (PrototypePlacedObjectData placed in area.runtimePrototypeData.placedObjects)
                    {
                        GameObject created = placed.placeableContents != null
                            ? EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetPlaceable(placed.placeableContents, this, new IntVector2(2, 2), true, false)
                            : EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetActors(placed.nonenemyBehaviour, this, new IntVector2(2, 2), false);
                        if (created != null)
                        {
                            created.transform.position = new Vector3(area.basePosition.x + 2.0625f, area.basePosition.y + 2, -0.1f);
                            EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetFields(this, placed, created);
                        }
                    }
                }
            }
            if (DarkSoulsRoomResetDependencies != null)
                foreach (RoomHandler child in DarkSoulsRoomResetDependencies) { child.SetReward(false); child.ResetPredefinedRoomLikeDarkSouls(); }
        }
    }
    public class DungeonData
    {
        public RoomHandler Entrance;
        public List<RoomHandler> rooms = new List<RoomHandler>();
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 point)
        { foreach (RoomHandler room in rooms) if (room.area.basePosition == point) return room; return null; }
        public CellData this[IntVector2 point] { get { return new CellData(); } }
    }
    public class Dungeon
    {
        public DungeonData data = new DungeonData();
        public int worlds, unexpectedWorlds;
        public void DarkSoulsReset(PlayerController player, bool drop, int cursed)
        { if (EtgMultiplayer.EtgMultiplayerPlugin.GunSoulDungeonResetPrefix()) unexpectedWorlds++; }
        private IEnumerator HandleDarkSoulsReset_CR(PlayerController player, bool drop, int cursed)
        {
            worlds++;
            GameManager.Instance.PauseRaw(true);
            EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetFade(Pixelator.Instance, 0.5f, false, 0);
            yield return null;
            RoomHandler room = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetTarget(data);
            IntVector2 cell = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetCell(room, 3, 3);
            player.transform.position = new Vector3(cell.x + 0.5f, cell.y + 0.5f, -0.1f);
            player.CurrentRoom = room;
            if (cursed > 0) { player.healthHaver.CursedMaximum = cursed; player.IsDarkSoulsHollow = true; }
            if (player.characterIdentity == PlayableCharacters.Robot) EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetArmor(player.healthHaver, 2);
            foreach (RoomHandler reset in data.rooms) EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetRooms(reset);
            EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetUnpause(GameManager.Instance);
            GameManager.Instance.PreventPausing = false;
            EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetInput(player, PlayerInputState.AllInput);
            EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetFallSpawn(player, 0);
            EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetFade(Pixelator.Instance, 0.5f, true, 0);
        }
    }
}
public static class FixtureExtensions
{
    public static RoomHandler GetAbsoluteRoom(this Vector3 point)
    { return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(new IntVector2((int)point.x, (int)point.y)); }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int slot; }
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private sealed class Peer { }
        private Peer FindPeerBySlot(int slot) { return null; }
        private bool DrillRoomRecoveryActive(Peer peer) { return false; }
        private void ReleaseGhostCorpse(int slot) { }
        private bool TryCoalesceWorldBroadcast(byte[] packet) { return false; }
        private bool TryCoalesceWorldSend(byte[] packet, PeerHandle peer) { return false; }
        private bool clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering;
        private bool gunSoulWorldOnlineResultApplied, gunSoulWorldRecoveryReady;
        private float clientRecoveryTimer;
        private uint gunSoulPersonalSequence, gunSoulWorldHistoryApplied;
        private readonly HashSet<uint> gunSoulWorldAppliedPlans = new HashSet<uint>();
        private sealed class GunSoulWorldTransfer { public GunSoulResetWire.Frame frame; }
        private GunSoulWorldTransfer gunSoulWorldPendingLive;
        private sealed class GunSoulRecoveryRevival
        {
            public PlayerController player;
            public DungeonData data;
            public int deaths, floor;
            public uint epoch, sequence;
            public IEnumerator landing;
        }
        private sealed class GunSoulRecoveryNativeIterator : IEnumerator, IDisposable
        {
            private readonly IEnumerator native;
            public GunSoulRecoveryNativeIterator(EtgMultiplayerPlugin plugin, GunSoulRecoveryRevival revival, IEnumerator inner) { native = inner; }
            public object Current { get { return native.Current; } }
            public bool MoveNext() { return native.MoveNext(); }
            public void Reset() { throw new NotSupportedException(); }
            public void Dispose() { ((IDisposable)native).Dispose(); }
        }
        private GunSoulRecoveryRevival gunSoulRecoveryRevival, startingGunSoulRecoveryRevival;
        private void ClearGunSoulRecoveryRevival() { gunSoulRecoveryRevival = null; }
        private void CaptureGunSoulWorldRetirements() { }
        private uint nextWorldObject;
        private void TrackGunSoulWorldObject(GunSoulResetWire.Step step, GameObject target, RoomHandler room)
        { if (step.objectId == 0) step.objectId = ++nextWorldObject; }
        private void RememberGunSoulWorldPlan(GunSoulResetPlan plan) { }
        private void BeginGunSoulWorldRecovery() { throw new NotSupportedException("Online recovery is covered by its dedicated fixture."); }
        private void ReceiveGunSoulWorldFrame(GunSoulResetWire.Frame frame) { throw new NotSupportedException("Online recovery is outside live reset tests."); }
        private void HandleGunSoulWorldRequest(byte[] packet, int slot) { throw new NotSupportedException("Online recovery request is outside live reset tests."); }
        private bool GunSoulLivePlayerReady() { return true; }
        private void TickGunSoulOnlineRecovery() { }
        private void ClearGunSoulWorldRecovery() { ClearGunSoulRecoveryRevival(); }
        private void CompleteGunSoulWorldRecovery() { throw new NotSupportedException(); }
        private void ReleaseRecoveryProtection() { throw new NotSupportedException(); }
        private void MarkClientRecoveryDirty() { throw new NotSupportedException(); }
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255;
        private const byte LifePhaseAlive = 0, LifePhaseRecovering = 5, LifePhaseReviveCommitted = 4;
        private const byte LifeReasonNone = 0, LifeReasonCommitted = 6, LifeProfileNone = 0;
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, hosting = true, localDowned = true, applyingNetworkRoom;
        private byte mySlot;
        private int myFloor = 1, hostFloorCounter = 1;
        private readonly uint sessionEpoch = 1;
        private readonly Guid wireSessionId = new Guid("50ef6c33-7792-4eeb-87f9-78e942b5620e");
        private PlayerController coopProtectedPlayer;
        private bool localCloneWaiting, localHeroEligible;
        private IEnumerator heroSacrificeRoutine;
        private PlayerController chestRevivingPlayer, bossRevivingPlayer;
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private IEnumerator cookieRevival;
        private int coopProtectedPlayerId = 1;
        private bool coopSavedPreventDamage, coopSavedCollisions, settlementPending, settlementFinalized;
        private Color coopSavedColor;
        private uint vitalsRevision, statsRevision;
        private float vitalsSendTimer, statsTimer, localRecoveryStart;
        private byte localLifePhase;
        private readonly bool[] connected = { true, true, true, true };
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private PlayerVitals localVitals = new PlayerVitals();
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> silentRetiredEnemyIds = new HashSet<int>();
        private PeerHandle manualPeer;
        private sealed class PlayerVitals { public byte flags; public int deaths = 1; public uint sequence; }
        private sealed class EnemyState { public AIActor actor; }
        private sealed class PlayerRunStats { public int revives; public uint revision; }
        private bool CoopSlotConnected(int slot) { return connected[slot]; }
        private Guid ParticipantForSlot(int slot) { byte[] value = new byte[16]; value[0] = (byte)(slot + 1); return new Guid(value); }
        private bool IsCoopDown(int slot) { return slot == mySlot ? localDowned : GetCoopLife(slot).downed; }
        private void SetLifePhase(CoopLife life, byte phase, byte reason) { life.phase = phase; life.reason = reason; }
        private PlayerRunStats GetRunStats(int slot) { return new PlayerRunStats(); }
        private void ApplyLocalCoopRevival() { }
        private void BroadcastCoopLife() { }
        private void RecoverCoopPitFall(PlayerController player) { }
        private void RestoreCoopStatusLayer(PlayerController player) { }
        private void RestoreCoopPlayerNative(PlayerController player, bool heal, bool owns, bool damage, bool collisions, Color color, Action validate)
        { if (heal) { player.healthHaver.health = 1; player.healthHaver.Armor = 2; } }
        private void ApplyCoopDowningNative(PlayerController player, Action validate) { player.CurrentInputState = PlayerInputState.NoInput; }
        private void LogBoth(string value) { }
        private readonly List<IEnumerator> routines = new List<IEnumerator>();
        private void StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) routines.Add(routine); else ((IDisposable)routine).Dispose(); }
        private void StopCoroutine(IEnumerator routine) { routines.Remove(routine); }
        private void AdvanceRoutines()
        { foreach (IEnumerator routine in new List<IEnumerator>(routines)) if (!routine.MoveNext()) { routines.Remove(routine); ((IDisposable)routine).Dispose(); } }
        private sealed class Delivery { public int from, to; public byte[] packet; }
        private static readonly List<Delivery> deliveries = new List<Delivery>();
        private void EnsureWireSession()
        { if (wireSessionId == Guid.Empty) throw new InvalidOperationException("Fixture has no wire session."); }
        private uint LocalOriginBinding() { return (uint)(mySlot + 1); }
        private static byte[] CopyInnerDatagram(byte[] packet)
        {
            WireEnvelope envelope;
            string error;
            if (!EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error))
                throw new InvalidOperationException("Invalid fixture world envelope: " + error);
            byte[] inner = new byte[envelope.InnerLength];
            Buffer.BlockCopy(packet, envelope.InnerOffset, inner, 0, inner.Length);
            return inner;
        }
        private void BroadcastPacket(byte[] packet)
        { for (int slot = 1; slot <= MaxPeers; slot++) if (connected[slot]) deliveries.Add(new Delivery { from = mySlot, to = slot, packet = CopyInnerDatagram(packet) }); }
        private void SendTo(byte[] packet, PeerHandle target) { deliveries.Add(new Delivery { from = mySlot, to = target.slot, packet = CopyInnerDatagram(packet) }); }
        private long worldPacketsDroppedNoSession;
        private static int checks, failures;
        private static void Check(bool accepted, string name)
        { checks++; if (!accepted) { failures++; Console.WriteLine("FAIL " + name); } }
        private sealed class Node
        {
            public EtgMultiplayerPlugin plugin;
            public GameManager game;
            public Pixelator pixels = new Pixelator();
            public void Enter() { Instance = plugin; GameManager.Instance = game; Pixelator.Instance = pixels; }
        }
        private static Node CreateNode(int slot, bool selected)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { mySlot = (byte)slot, IsClient = slot != 0,
                localGunSoulWaiting = selected, localGunSoulCursedMaximum = 1, manualPeer = new PeerHandle { slot = 0 } };
            PlayerController player = new PlayerController { IsGhost = true, IsDarkSoulsHollow = selected,
                characterIdentity = selected ? PlayableCharacters.Robot : PlayableCharacters.Marine };
            Dungeon dungeon = new Dungeon();
            for (int index = 0; index < 18; index++)
            {
                RoomHandler room = new RoomHandler();
                room.area.basePosition = new IntVector2(index * 10 + 10, 10);
                if (index > 0)
                {
                    DungeonPlaceableBehaviour prefab = new DungeonPlaceableBehaviour();
                    room.area.runtimePrototypeData.placedObjects.Add(new PrototypePlacedObjectData { nonenemyBehaviour = prefab });
                }
                dungeon.data.rooms.Add(room);
            }
            dungeon.data.Entrance = dungeon.data.rooms[0];
            player.CurrentRoom = dungeon.data.rooms[1];
            plugin.coopProtectedPlayer = player;
            for (int member = 0; member <= MaxPeers; member++)
            {
                plugin.playerVitals[member] = new PlayerVitals { flags = 1 };
                plugin.coopLives[member] = new CoopLife { identity = plugin.ParticipantForSlot(member), downed = true, deaths = 1 };
            }
            return new Node { plugin = plugin, game = new GameManager { PrimaryPlayer = player, Dungeon = dungeon } };
        }

        private static void FullScenario(int selected)
        {
            deliveries.Clear(); Time.unscaledTime = 0;
            Node[] nodes = new Node[4];
            for (int slot = 0; slot < nodes.Length; slot++) nodes[slot] = CreateNode(slot, slot == selected);
            Node host = nodes[0]; host.Enter();
            host.plugin.playerVitals[selected].flags = 33;
            Check(host.plugin.TryBeginGunSoulReset(), "host starts a real waiting holder plan");
            Check(host.plugin.gunSoulReset.frame.selected == selected, "selected holder preserved");
            byte[] ahead = new byte[12]; ahead[5] = 3; Array.Copy(BitConverter.GetBytes(1u), 0, ahead, 8, 4);
            host.plugin.HandleGunSoulAck(ahead, 1);
            Check(!host.plugin.gunSoulReset.receipts.ContainsKey(1), "future phase ACK is not readiness");
            bool droppedBegin = false, droppedPart = false;
            for (int round = 0; round < 32; round++)
            {
                Time.unscaledTime += 0.2f;
                foreach (Node node in nodes) { node.Enter(); node.plugin.AdvanceRoutines(); node.plugin.TickGunSoulReset(); }
                List<Delivery> pending = new List<Delivery>(deliveries); deliveries.Clear(); pending.Reverse();
                foreach (Delivery delivery in pending)
                {
                    if (!droppedBegin && delivery.to == 3 && delivery.packet[4] == GunSoulResetWire.Message && delivery.packet[5] == 1)
                    { droppedBegin = true; continue; }
                    if (!droppedPart && delivery.to == 2 && delivery.packet[4] == GunSoulResetWire.Message && delivery.packet[5] == 2)
                    { droppedPart = true; continue; }
                    nodes[delivery.to].Enter();
                    if (delivery.packet[4] == GunSoulResetWire.Message)
                    {
                        nodes[delivery.to].plugin.HandleGunSoulReset(delivery.packet);
                        nodes[delivery.to].plugin.HandleGunSoulReset(delivery.packet);
                    }
                    else if (delivery.packet[4] == GunSoulResetWire.AckMessage)
                        nodes[delivery.to].plugin.HandleGunSoulAck(delivery.packet, delivery.from);
                }
            }
            for (int slot = 0; slot < nodes.Length; slot++)
            {
                Node node = nodes[slot]; node.Enter();
                PlayerController player = node.game.PrimaryPlayer;
                Check(node.plugin.gunSoulReset == null && !node.game.IsPaused, "all endpoints release once " + slot);
                Check(node.game.Dungeon.worlds == 1 && node.game.Dungeon.unexpectedWorlds == 0, "one native-world dispatch per endpoint " + slot);
                Check(player.nativeRevives == (slot == selected ? 1 : 0), "only selected native personal revival " + slot);
                Check(slot == selected ? !node.plugin.localDowned && player.healthHaver.Armor == 2
                    : node.plugin.localDowned && player.healthHaver.health == 0 && player.healthHaver.Armor == 0,
                    "selected two-armor and other downed ownership " + slot);
                Check(player.fallSpawns == (slot == selected ? 1 : 0) && player.CurrentInputState == PlayerInputState.NoInput,
                    "native fall owned by selected and no forced input " + slot);
                Check(node.pixels.reveal == 1, "one held fade released " + slot);
                for (int index = 1; index < node.game.Dungeon.data.rooms.Count; index++)
                {
                    RoomHandler room = node.game.Dungeon.data.rooms[index];
                    Check(room.resets == 1 && room.closed == 1 && room.npcResets == 1 && room.unsealed == 1,
                        "matching real room tail " + slot + "/" + index);
                    Check(room.randomReads == (slot == 0 ? 1 : 0), "client does not reroll placement " + slot + "/" + index);
                    Check(room.area.runtimePrototypeData.placedObjects[0].nonenemyBehaviour.spawns == 1,
                        "actual chosen nonactor replay once " + slot + "/" + index);
                }
            }
            Check(droppedBegin && droppedPart, "loss cases really exercised");
            host.Enter();
            Check(!host.plugin.TryBeginGunSoulReset(), "finished selected no longer waiting");
        }

        public static int Main(string[] arguments)
        {
            Node node = CreateNode(0, false); node.Enter();
            Check(!node.plugin.TryBeginGunSoulReset(), "no holder keeps normal team end");
            node.plugin.playerVitals[3].flags = 33; node.plugin.playerVitals[1].flags = 33;
            Check(node.plugin.TryBeginGunSoulReset() && node.plugin.gunSoulReset.frame.selected == 1,
                "lowest connected waiting holder wins");
            node.plugin.ClearGunSoulReset();
            Check(node.plugin.gunSoulReset == null && node.plugin.routines.Count == 0 && !node.game.IsPaused,
                "clear cancels only owned world and pause");
            Node selectedHost = CreateNode(0, true); selectedHost.Enter();
            selectedHost.game.PrimaryPlayer.CurrentInputState = PlayerInputState.AllInput;
            Check(selectedHost.plugin.TryBeginGunSoulReset() && selectedHost.plugin.gunSoulReset.frame.selected == 0
                && selectedHost.game.PrimaryPlayer.CurrentInputState == PlayerInputState.NoInput,
                "selected local holder enters NoInput during Gun Soul reset");
            selectedHost.plugin.ClearGunSoulReset();
            Check(selectedHost.game.PrimaryPlayer.CurrentInputState == PlayerInputState.AllInput
                && !selectedHost.game.IsPaused && selectedHost.pixels.reveal >= 1,
                "clear gun soul reset restores player input alongside unpause");
            node = CreateNode(2, true); node.Enter();
            node.plugin.localGunSoulWaiting = false;
            Check(!NetworkGunSoulDeathPrefix(node.game.PrimaryPlayer, true, 1) && node.game.PrimaryPlayer.piles == 1
                && node.game.PrimaryPlayer.money == 0 && node.game.PrimaryPlayer.pileMoney == 71
                && node.game.PrimaryPlayer.healthHaver.health == 0, "death waits with native private pile not healing");
            NetworkGunSoulDeathPrefix(node.game.PrimaryPlayer, true, 1);
            Check(node.game.PrimaryPlayer.piles == 1, "duplicate item death callbacks do not duplicate pile");
            node.plugin.RestoreCoopPlayer(false);
            Check(!node.plugin.localGunSoulWaiting, "ordinary restoration cancels waiting");
            node = CreateNode(1, false); node.Enter();
            RoomHandler room = node.game.Dungeon.data.rooms[2]; AIActor actor = new AIActor(); room.AddEnemy(actor);
            node.plugin.gunSoulReset = new GunSoulResetPlan { running = true };
            Check(GunSoulRoomEnemies(room) == null, "client preserves authoritative actor replicas");
            node.plugin.gunSoulReset.steps.Add(new GunSoulResetWire.Step { x = 30, y = 10, reset = true });
            Check(GunSoulRoomShouldReset(room), "client applies host reset despite own primary visibility");
            node.plugin.ClearGunSoulReset();
            GunSoulResetWire.Frame value = new GunSoulResetWire.Frame { sequence = 3, phase = 2, selected = 1, members = 15,
                participant = node.plugin.ParticipantForSlot(1), deaths = 1,
                targetX = 10, targetY = 10, cellX = 11, cellY = 11 };
            value.steps.Add(new GunSoulResetWire.Step { x = 20, y = 10, reset = true, rewarded = true });
            byte[] encoded = GunSoulResetWire.Encode(value, ProtocolRevision); GunSoulResetWire.Frame decoded;
            Check(BitConverter.ToUInt32(encoded, 0) == Magic && GunSoulResetWire.TryRead(encoded, ProtocolRevision, out decoded)
                && decoded.steps[0].reset && decoded.steps[0].rewarded, "real frame encoding and typed boundary");
            encoded[7]--;
            Check(!GunSoulResetWire.TryRead(encoded, ProtocolRevision, out decoded), "external revision rejected once");
            value.selected = 4;
            Check(!GunSoulResetWire.TryRead(GunSoulResetWire.Encode(value, ProtocolRevision), ProtocolRevision, out decoded), "external selected slot boundary");
            value.selected = 1;
            for (int index = 1; index < GunSoulResetWire.StepsPerPart; index++) value.steps.Add(new GunSoulResetWire.Step());
            Check(GunSoulResetWire.Encode(value, ProtocolRevision).Length <= 1164, "frame fits real inner datagram budget");
            ILScenario();
            if (arguments.Length != 0) MetadataScenario(arguments[0]);
            FullScenario(0); FullScenario(2);
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }

        private static void ILScenario()
        {
            ILGenerator emitter = new DynamicMethod("GunSoulLabels", typeof(void), Type.EmptyTypes).GetILGenerator();
            Label normal = emitter.DefineLabel(), finish = emitter.DefineLabel();
            CodeInstruction occlusion = new CodeInstruction(OpCodes.Call, AccessTools.PropertyGetter(typeof(Pixelator), "Instance"));
            occlusion.labels.Add(finish);
            CodeInstruction regular = new CodeInstruction(OpCodes.Nop); regular.labels.Add(normal);
            CodeInstruction[] body = {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Brfalse, normal),
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(RoomHandler), "DarkSoulsRoomResetDependencies")),
                new CodeInstruction(OpCodes.Pop), new CodeInstruction(OpCodes.Ret), regular,
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(RoomHandler), "area")),
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(CellArea), "IsProceduralRoom")), new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Nop), new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RoomHandler), "HandleFields")),
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, GunSoulActiveEnemies), new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Br, finish), occlusion,
                new CodeInstruction(OpCodes.Nop), new CodeInstruction(OpCodes.Nop), new CodeInstruction(OpCodes.Nop), new CodeInstruction(OpCodes.Nop),
                new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(Pixelator), "ProcessOcclusionChange")), new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Ret)
            };
            CodeInstruction[] patched = GunSoulRoomTranspiler(body).ToArray();
            Check(patched[0].opcode == OpCodes.Ldarg_0 && Equals(patched[2].operand, normal), "real room gate keeps native skip-normal branch target");
            Check(patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulReplayPlacement"))) == 1
                && patched.Any(instruction => instruction.opcode == OpCodes.Brtrue && Equals(instruction.operand, finish)),
                "real placement skips to original occlusion label");
            Check(patched.Any(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulRoomEnemies")))
                && patched.Any(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulResetFields"))),
                "real room instructions replace receiver-consuming calls");
            Check(body[3].opcode == OpCodes.Ldfld && body[14].opcode == OpCodes.Ldfld, "room transpiler does not mutate source instructions");
            CodeInstruction[] world = {
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(DungeonData), "Entrance")),
                new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(ExtraLifeItem), "LastActivatedBonfire")),
                new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(HealthHaver), "set_Armor")),
                new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(RoomHandler), "GetCenteredVisibleClearSpot")),
                new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(Pixelator), "FadeToBlack"))
            };
            CodeInstruction[] rewritten = GunSoulWorldTranspiler(world).ToArray();
            Check(rewritten.Length == 5 && rewritten.All(instruction => instruction.opcode == OpCodes.Call), "real world sites preserve one instruction per call");
            Check(((MethodInfo)rewritten[0].operand).GetParameters()[0].ParameterType == typeof(DungeonData)
                && ((MethodInfo)rewritten[1].operand).GetParameters().Length == 0
                && ((MethodInfo)rewritten[2].operand).GetParameters().Length == 2,
                "world static adapters consume original receiver and arguments");
        }

        private static void MetadataScenario(string assemblyPath)
        {
            using (Mono.Cecil.AssemblyDefinition assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(assemblyPath))
            {
                Mono.Cecil.TypeDefinition rooms = assembly.MainModule.Types.First(type => type.FullName == "Dungeonator.RoomHandler");
                Mono.Cecil.MethodDefinition roomMethod = rooms.Methods.First(method => method.Name == "ResetPredefinedRoomLikeDarkSouls");
                Mono.Cecil.TypeDefinition dungeon = assembly.MainModule.Types.First(type => type.FullName == "Dungeonator.Dungeon");
                Mono.Cecil.TypeDefinition iterator = dungeon.NestedTypes.First(type => type.Name.Contains("HandleDarkSoulsReset_CR"));
                Mono.Cecil.MethodDefinition worldMethod = iterator.Methods.First(method => method.Name == "MoveNext");
                Dictionary<string, MemberInfo> members = new Dictionary<string, MemberInfo> {
                    { "Dungeonator.RoomHandler::DarkSoulsRoomResetDependencies", AccessTools.Field(typeof(RoomHandler), "DarkSoulsRoomResetDependencies") },
                    { "Dungeonator.RoomHandler::activeEnemies", GunSoulActiveEnemies },
                    { "Dungeonator.CellArea::IsProceduralRoom", AccessTools.Field(typeof(CellArea), "IsProceduralRoom") },
                    { "Dungeonator.DungeonData::Entrance", AccessTools.Field(typeof(DungeonData), "Entrance") },
                    { "ExtraLifeItem::LastActivatedBonfire", AccessTools.Field(typeof(ExtraLifeItem), "LastActivatedBonfire") },
                    { "Pixelator::get_Instance", AccessTools.PropertyGetter(typeof(Pixelator), "Instance") },
                    { "Pixelator::ProcessOcclusionChange", AccessTools.Method(typeof(Pixelator), "ProcessOcclusionChange") },
                    { "Pixelator::FadeToBlack", AccessTools.Method(typeof(Pixelator), "FadeToBlack") },
                    { "Dungeonator.RoomHandler::ResetPredefinedRoomLikeDarkSouls", AccessTools.Method(typeof(RoomHandler), "ResetPredefinedRoomLikeDarkSouls") },
                    { "Dungeonator.RoomHandler::HandleFields", AccessTools.Method(typeof(RoomHandler), "HandleFields") },
                    { "Dungeonator.RoomHandler::GetCenteredVisibleClearSpot", AccessTools.Method(typeof(RoomHandler), "GetCenteredVisibleClearSpot") },
                    { "Dungeonator.DungeonPlaceable::InstantiateObject", AccessTools.Method(typeof(DungeonPlaceable), "InstantiateObject",
                        new[] { typeof(RoomHandler), typeof(IntVector2), typeof(bool), typeof(bool) }) },
                    { "DungeonPlaceableBehaviour::InstantiateObject", AccessTools.Method(typeof(DungeonPlaceableBehaviour), "InstantiateObject") },
                    { "DungeonPlaceableBehaviour::InstantiateObjectOnlyActors", AccessTools.Method(typeof(DungeonPlaceableBehaviour), "InstantiateObjectOnlyActors") },
                    { "HealthHaver::set_Armor", AccessTools.Method(typeof(HealthHaver), "set_Armor") },
                    { "GameManager::ForceUnpause", AccessTools.Method(typeof(GameManager), "ForceUnpause") },
                    { "PlayerController::set_CurrentInputState", AccessTools.Method(typeof(PlayerController), "set_CurrentInputState") },
                    { "PlayerController::DoInitialFallSpawn", AccessTools.Method(typeof(PlayerController), "DoInitialFallSpawn") }
                };
                foreach (Mono.Cecil.MethodDefinition method in new[] { roomMethod, worldMethod })
                {
                    ILGenerator labels = new DynamicMethod("MetadataLabels", typeof(void), Type.EmptyTypes).GetILGenerator();
                    Dictionary<Mono.Cecil.Cil.Instruction, Label> targets = new Dictionary<Mono.Cecil.Cil.Instruction, Label>();
                    foreach (Mono.Cecil.Cil.Instruction instruction in method.Body.Instructions)
                    {
                        Mono.Cecil.Cil.Instruction target = instruction.Operand as Mono.Cecil.Cil.Instruction;
                        if (target != null && !targets.ContainsKey(target)) targets[target] = labels.DefineLabel();
                        Mono.Cecil.Cil.Instruction[] branches = instruction.Operand as Mono.Cecil.Cil.Instruction[];
                        if (branches != null) foreach (Mono.Cecil.Cil.Instruction branch in branches)
                            if (!targets.ContainsKey(branch)) targets[branch] = labels.DefineLabel();
                    }
                    List<CodeInstruction> instructions = new List<CodeInstruction>();
                    foreach (Mono.Cecil.Cil.Instruction instruction in method.Body.Instructions)
                    {
                        OpCode opcode = (OpCode)typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
                            .First(field => ((OpCode)field.GetValue(null)).Name == instruction.OpCode.Name).GetValue(null);
                        object operand = instruction.Operand;
                        Mono.Cecil.MemberReference member = operand as Mono.Cecil.MemberReference;
                        MemberInfo replacement;
                        if (member != null && members.TryGetValue(member.DeclaringType.FullName + "::" + member.Name, out replacement)) operand = replacement;
                        Mono.Cecil.Cil.Instruction target = instruction.Operand as Mono.Cecil.Cil.Instruction;
                        if (target != null) operand = targets[target];
                        Mono.Cecil.Cil.Instruction[] branches = instruction.Operand as Mono.Cecil.Cil.Instruction[];
                        if (branches != null) operand = branches.Select(branch => targets[branch]).ToArray();
                        CodeInstruction converted = new CodeInstruction(opcode, operand);
                        Label label;
                        if (targets.TryGetValue(instruction, out label)) converted.labels.Add(label);
                        instructions.Add(converted);
                    }
                    CodeInstruction[] patched = (method == roomMethod ? GunSoulRoomTranspiler(instructions) : GunSoulWorldTranspiler(instructions)).ToArray();
                    if (method == roomMethod)
                        foreach (Mono.Cecil.Cil.Instruction instruction in method.Body.Instructions)
                        {
                            Mono.Cecil.MethodReference call = instruction.Operand as Mono.Cecil.MethodReference;
                            if (call == null || (call.Name != "InstantiateObject" && call.Name != "InstantiateObjectOnlyActors")) continue;
                            string adapter = call.DeclaringType.FullName == "Dungeonator.DungeonPlaceable" ? "GunSoulResetPlaceable"
                                : call.Name == "InstantiateObjectOnlyActors" ? "GunSoulResetActors" : "GunSoulResetObjects";
                            Check(AccessTools.Method(typeof(EtgMultiplayerPlugin), adapter).GetParameters().Length
                                == call.Parameters.Count + (call.HasThis ? 1 : 0)
                                && instruction.Previous.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_0,
                                "actual native optional default and adapter stack match " + instruction.Offset);
                        }
                    Check(method.Body.ExceptionHandlers.Count == 0, "actual native metadata has no displaced exception block " + method.Name);
                    if (method == roomMethod)
                    {
                        Check(instructions.Count == 658 && patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulRoomShouldReset"))) == 1,
                            "actual native 658-IL room gate replaced once");
                        Check(patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulReplayPlacement"))) == 1
                            && patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulRoomEnemies"))) == 4,
                            "actual native placement and four enemy reads adapted");
                        Check(patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulResetFields"))) == 1
                            && patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(RoomHandler), "ResetPredefinedRoomLikeDarkSouls"))) == 2,
                            "actual native fields and dependency recursion preserved");
                    }
                    else
                    {
                        Check(instructions.Count == 214 && patched.Length == instructions.Count, "actual native 214-IL world shape unchanged");
                        Check(patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulResetTarget"))) == 1
                            && patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulResetCell"))) == 1,
                            "actual native target receiver and cell sites adapted");
                        Check(patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulResetArmor"))) == 1
                            && patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulResetFallSpawn"))) == 1
                            && patched.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulResetFade"))) == 2,
                            "actual native armor fall and both fade sites adapted");
                    }
                }
            }
        }
    }
}
