using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Issue #6 active-item authority: the pending-request ownership contract.
//
// The members under test are the *unmodified product members* extracted from
// src/EtgMultiplayerActiveEffects.cs by tools/extract_product_members.ps1:
// SubmitActiveProfile, HandleActiveItemUsed, SendActiveItemUsed, SendActiveItemRequest, BuildActiveItemRequest,
// TickActiveItemRequests, ApplyHealOnThisProcess, MarkActiveItemHealApplied, ActiveItemHealKey,
// PendingActiveItemRequest and the fields/constants they read.  The stand-ins below exist only for
// the Unity/native object boundaries (Vector2/GameObject/PickupObjectDatabase/GameManager/
// PlayerController/HealthHaver/StatModifier), the session transport (SendWorldPacket /
// BroadcastWorldPacket) and the escape/Drill *world* halves that need a live dungeon - the target of
// this suite is the client-side answer bookkeeping, and it says so instead of pretending the
// stubbed halves were exercised. Drill geometry and member admission remain in their separate suite.
namespace Dungeonator { }
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator *(Vector2 a, float scale) { return new Vector2(a.x * scale, a.y * scale); }
        public static Vector2 operator /(Vector2 a, float scale)
        {
            return new Vector2(scale == 0f ? 0f : a.x / scale, scale == 0f ? 0f : a.y / scale);
        }
        public IntVector2 ToIntVector2() { return new IntVector2((int)x, (int)y); }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object other) { return other is Vector2 && this == (Vector2)other; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0f); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public Vector2 XY() { return new Vector2(x, y); }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
    }
    public struct Quaternion { public static Quaternion identity = new Quaternion(); }
    public class Object
    {
        // Presentation-only entry: recorded, never executed natively.
        public static int instantiations;
        // A build whose scene cannot create the effect object right now: the presentation throws, and
        // the product must treat that as "not applied yet" rather than confirming it.
        public static bool failNextInstantiate;
        public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation)
        {
            if (failNextInstantiate)
            {
                failNextInstantiate = false;
                throw new InvalidOperationException("fixture-induced presentation failure");
            }
            instantiations++;
            return original;
        }
        public static void Destroy(Object obj) { }
    }
    public class GameObject : Object
    {
        public string name = "effect";
        public Transform transform = new Transform();
        private readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public T GetOrAddComponent<T>() where T : class, new()
        {
            object component;
            if (!components.TryGetValue(typeof(T), out component))
                components[typeof(T)] = component = new T();
            return (T)component;
        }
        public void SetComponent<T>(T component) where T : class { components[typeof(T)] = component; }
        public T GetComponent<T>() where T : class
        {
            object component;
            if (components.TryGetValue(typeof(T), out component)) return (T)component;
            foreach (object value in components.Values)
            {
                T typed = value as T;
                if (typed != null) return typed;
            }
            return null;
        }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class { return null; }
    }
    public class Transform
    {
        public Vector3 position;
        public Transform parent;
    }
    // Native action boundaries for the authority's own profile branches: the explosion and the goop
    // manager are the game's; the stand-ins only record that the product decided to run them.
    public static class Exploder
    {
        public static int explosions;
        public static ExplosionData lastData;
        public static void Explode(Vector3 point, ExplosionData data, Vector2 ignore)
        {
            explosions++;
            lastData = data;
        }
    }
    public class GoopDefinition { }
    public class DeadlyDeadlyGoopManager
    {
        public static int totalCircles;
        public static float lastRadius;
        public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition definition)
        {
            return new DeadlyDeadlyGoopManager();
        }
        public int circles, lines;
        public void TimedAddGoopCircle(Vector2 center, float radius, float duration)
        {
            circles++;
            totalCircles++;
            lastRadius = radius;
        }
        public void TimedAddGoopLine(Vector2 start, Vector2 end, float radius, float duration) { lines++; }
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public sealed class WaitForSeconds
    {
        public readonly float Seconds;
        public WaitForSeconds(float seconds) { Seconds = seconds; }
    }
    // Deterministic stand-in for the shuffle inside the authority's own destination rule: returning
    // the low bound makes the pass a fixed permutation, so a single eligible room is always the pick.
    public static class Random { public static float value { get { return .9f; } } public static int Range(int min, int max) { return min; } }
    public struct Color { public static Color white; }
}
public static class BraveTime
{
    public static float ScaledTimeSinceStartup;
}
public static class AuthorityShuffle
{
    public static List<T> Shuffle<T>(this List<T> values) { return values; }
}
public static class GlobalDungeonData
{
    public enum ValidTilesets { CASTLEGEON, GUNGEON, FORGEGEON, HELLGEON, CATHEDRALGEON }
}
public enum GungeonFlags { ITEMSPECIFIC_YELLOW_CHAMBER }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public void SetFlag(GungeonFlags flag, bool value) { }
}
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public int FadeToColorCalls;
    public float LastFadeDuration, LastFadeHold;
    public Color LastFadeColor;
    public bool LastFadeReverse;
    public void FadeToBlack(float duration) { }
    public void FadeToColor(float duration, Color color, bool reverse) { }
    public void FadeToColor(float duration, Color color, bool reverse, float hold)
    {
        FadeToColorCalls++; LastFadeDuration=duration; LastFadeColor=color; LastFadeReverse=reverse; LastFadeHold=hold;
    }
}
public class SecretDoor { public void BreakOpen() { } }
public class SecretRoomManager
{
    public List<SecretDoor> doorObjects = new List<SecretDoor>();
    public void HandleDoorBrokenOpen(SecretDoor door) { }
}
public static class ChestTeleporterItem { public static RoomHandler FindBossFoyer() { return null; } }

public class PickupObject
{
    public int PickupObjectId;
    public string name = "item";
    public GameObject gameObject = new GameObject();
    public PickupObject() { gameObject.SetComponent(this); }
}
public class Gun : PickupObject { }
public class PassiveItem : PickupObject { }
public class PlayerItem : PickupObject
{
    public bool consumable;
    public int numberOfUses = 1;
    public int CurrentRoomCooldown { get; set; }
    public float CurrentTimeCooldown { get; set; }
    public float CurrentDamageCooldown { get; set; }
    public void DidDamage(PlayerController player, float damage) { }
}
public class HealPlayerItem : PlayerItem
{
    public GameObject healVFX;
    public float healingAmount = 1000f;
    public bool IsOrange;
}
public class ExplosionData { public GameObject effect = new GameObject(); public float damage; }
public class TargetedAttackPlayerItem : PlayerItem
{
    public float maxDistance = 10f;
    public ExplosionData strikeExplosionData = new ExplosionData();
    public bool doesStrike = true;
    public bool doesGoop = true;
    public GoopDefinition goopDefinition = new GoopDefinition();
    public float goopRadius = 2f;
}
public static class PlayerStats
{
    public enum StatType { Health, Damage }
}
public sealed class StatModifier
{
    public enum ModifyMethod { ADDITIVE, MULTIPLICATIVE }
    public float amount;
    public ModifyMethod modifyType;
    public PlayerStats.StatType statToBoost;
}
public class HealthHaver
{
    public float Health;
    public float healed;
    public bool IsAlive = true;
    public bool IsDead { get { return !IsAlive; } }
    public void ApplyHealing(float amount) { healed += amount; Health += amount; }
}
public class PlayerStatsComponent
{
    public int recalculations;
    public void RecalculateStats(PlayerController player) { recalculations++; }
}
public class KnockbackDoer
{
    public void TriggerTemporaryKnockbackInvulnerability(float seconds) { }
}
public class PlayerController
{
    public GameObject PlayEffectOnActor(GameObject effect, Vector3 offset) { return effect; }
    public enum EscapeSealedRoomStyle { TELEPORTER }
    public GameObject gameObject = new GameObject();
    public HealthHaver healthHaver = new HealthHaver();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public int maxActiveItemsHeld = 2;
    public void GetEquippedWith(PlayerItem item, bool switchTo = false)
    {
        if (item != null && !activeItems.Contains(item)) activeItems.Add(item);
    }
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public PlayerStatsComponent stats = new PlayerStatsComponent();
    public Vector2 CenterPosition;
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
    // Native boundary: the real teleport is the game's; the stand-in only records that the product's
    // own helper decided to move this body, and where.
    public int teleports;
    public bool PauseMovement;
    private IEnumerator movement;
    public Vector2 lastTeleport;
    public void TeleportToPoint(Vector2 target, bool usePortal)
    {
        teleports++;
        lastTeleport = target;
    }
    public void EscapeRoom(EscapeSealedRoomStyle style, bool reset, RoomHandler room)
    {
        movement = MoveAfterNativeDelay(room);
        EtgMultiplayer.EtgMultiplayerPlugin.Instance.TestStartMovement(this, movement);
    }
    private IEnumerator MoveAfterNativeDelay(RoomHandler room)
    {
        yield return new WaitForSeconds(.6f);
        while (PauseMovement) yield return null;
        TeleportToPoint(room.GetRandomAvailableCell(new IntVector2(2, 2), CellTypes.FLOOR).Value.ToCenterVector2(), true);
        EtgMultiplayer.EtgMultiplayerPlugin.TeleporterMovementApplied(movement);
    }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    // The world the local body would be moved in: a delivery that arrives before it exists must be
    // answered with "nothing was applied", never with an applied-key that freezes the result.
    public static bool worldNotReadyOnce;
    public static bool HasInstance
    {
        get
        {
            if (worldNotReadyOnce) { worldNotReadyOnce = false; return false; }
            return true;
        }
    }
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon = new Dungeon();
    public void DelayedLoadNextLevel(float delay) { throw new NotSupportedException("Floor load outside legacy authority fixture"); }
    public void DelayedLoadCustomLevel(float delay, string scene) { throw new NotSupportedException("Floor load outside legacy authority fixture"); }
    public static void DoMidgameSave(GlobalDungeonData.ValidTilesets tileset) { throw new NotSupportedException("Save outside legacy authority fixture"); }
}
// --- C10 host-side boundaries: the dungeon/room surface the authority's own preflight reads -------
public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public Vector2 ToCenterVector2() { return new Vector2(x + 0.5f, y + 0.5f); }
}
public static class Mathf
{
    public static int RoundToInt(float value) { return (int)Math.Round(value); }
    public static float Min(float left, float right) { return Math.Min(left, right); }
}
public static class CellTypes { public const int FLOOR = 1; }
public static class PrototypeDungeonRoom
{
    public enum RoomCategory { NORMAL, REWARD }
    public enum RoomNormalSubCategory { NORMAL, TRAP, COMBAT }
}
public class RoomArea
{
    public IntVector2 basePosition;
    public string PrototypeRoomName = "room";
    public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.NORMAL;
    public bool PrototypeLostWoodsRoom;
    public bool IsProceduralRoom;
    public PrototypeDungeonRoom.RoomNormalSubCategory PrototypeRoomNormalSubcategory =
        PrototypeDungeonRoom.RoomNormalSubCategory.NORMAL;
}
public class RoomHandler
{
    public enum ActiveEnemyType { All, RoomClear }
    public RoomArea area = new RoomArea();
    public bool IsStandardRoom = true;
    public bool EverHadEnemies = true;
    public bool IsShop;
    public bool IsSecretRoom;
    public SecretRoomManager secretRoomManager;
    public bool CompletelyPreventLeaving;
    public IEnumerable<IPlayerInteractable> GetRoomInteractables() { return new IPlayerInteractable[0]; }
    public int enemies;
    public int singleTelefrags, roomTelefrags;
    public int resets;
    public int GetActiveEnemiesCount(ActiveEnemyType type) { return enemies; }
    public bool HasActiveEnemies(ActiveEnemyType type) { return enemies > 0; }
    public IntVector2? GetNearestAvailableCell(Vector2 point, IntVector2 size, int cellTypes)
    {
        // The room's own placement rule resolves a nearby free cell; it is deliberately not the point
        // that came in, so "the answer carries the placed cell, not the request" is observable.
        return new IntVector2((int)point.x + 2, (int)point.y + 3);
    }
    // Native boundary for the local application halves: the real room picks the landing spot; the
    // stand-in keeps the room's own base position so the applied room stays observable.
    public IntVector2? GetRandomAvailableCell(IntVector2 size, int cellTypes)
    {
        return new IntVector2(area.basePosition.x, area.basePosition.y);
    }
    public IntVector2 GetCenteredVisibleClearSpot(int width, int height)
    {
        return new IntVector2(area.basePosition.x, area.basePosition.y);
    }
    public void ResetPredefinedRoomLikeDarkSouls() { resets++; }
    public int upstreamUnlocks;
    public void EnsureUpstreamLocksUnlocked() { upstreamUnlocks++; }
}
public class DungeonData
{
    public List<RoomHandler> rooms = new List<RoomHandler>();
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 p)
    {
        for (int i = 0; i < rooms.Count; i++)
        {
            RoomHandler room = rooms[i];
            if (room == null || room.area == null) continue;
            if (room.area.basePosition.x / 10 == p.x / 10 && room.area.basePosition.y / 10 == p.y / 10)
                return room;
        }
        return rooms.Count > 0 ? rooms[0] : null;
    }
}
public class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
public class Dungeon { public DungeonData data = new DungeonData(); public TileIndices tileIndices = new TileIndices(); }
public class TeleporterPrototypeItem : PlayerItem
{
    private void TelefragRandomEnemy(RoomHandler room) { room.singleTelefrags++; }
    private void TelefragRoom(RoomHandler room) { room.roomTelefrags++; }

    public float ChanceToGoToNextFloor = .01f, ChanceToGoToEyeballRoom = .01f, ChanceToGoToSpecialRoom = .1f,
        ChanceToGoToBossFoyer = .05f, ChanceToGoToSecretFloor = .01f;
}
// Native Drill surfaces required by the real authority branches, not exercised by this suite.
public class PaydayDrillItem : PlayerItem { }
public interface IPlayerInteractable { }
public class Chest : IPlayerInteractable
{
    public Transform transform = new Transform();
    public bool IsLocked, IsLockBroken, IsMimic;
    public float GetOverrideMaxDistance() { return 1f; }
    public float GetDistanceToPoint(Vector2 point) { return ((Vector2)transform.position - point).magnitude; }
}
public class SpawnObjectPlayerItem : PlayerItem
{
    public bool RequireEnemiesInRoom;
    public string enemyGuidToSpawn = "enemy-guid";
    public float tossForce = 1f;
}
// Current sources supply the real actor-owned component and composition helper.
namespace UnityEngine { public class MonoBehaviour : Object { } }
#if !RADIAL_SLOW_COMPOSITION_HELPER
// The pre-extraction historical fixture compiled just the Plugin member, not the component.
public sealed class EtgmRadialSlowSources
{
    internal readonly Dictionary<IEnumerator, float> sources = new Dictionary<IEnumerator, float>();
}
#endif
public class AIActor
{
    public GameObject gameObject = new GameObject();
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsNormalEnemy = true;
    public Vector2 CenterPosition;
    public float LocalTimeScale = 1f;
    public string EnemyGuid = "enemy-guid";
}
public class PortableTurretController { public float maxDuration = 5f; }
public class EnemyState { public AIActor actor; public int floor; }
public class SummonedEntity
{
    public GameObject entity;
    public int slot;
    public int itemId;
    public uint ordinal;
    public string guid;
    public Vector2 at;
    public int floor;
    public float lifetime;
}
public class FlippableCover
{
    public string name = "cover";
    public Transform transform = new Transform();
}
public class FoldingTableItem : PlayerItem { public GameObject TableToSpawn = new GameObject(); }
public class RadialSlowItem : PlayerItem
{
    public float EffectRadius = 5f, InTime = 0.1f, HoldTime = 0.5f, OutTime = 0.1f, MaxTimeModifier = 0.5f;
}
public class ActiveShieldItem : PlayerItem { public float MaxShieldTime = 5f; }
public class CheeseWheelItem : PlayerItem { public float duration = 10f; }
public class CorpseExplodeActiveItem : PlayerItem { public ExplosionData CorpseExplosionData = new ExplosionData(); }
public class DirectionalAttackActiveItem : PlayerItem
{
    public bool doesGoop = true;
    public GoopDefinition goopDefinition = new GoopDefinition();
    public float startDistance = 1f, attackLength = 4f, barrageRadius = 2f;
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id)
    {
        PickupObject item;
        return Items.TryGetValue(id, out item) ? item : null;
    }
}

namespace EtgMultiplayer
{
    // The session transport's peer identity, reduced to what the product members under test touch:
    // it is only ever handed to the stubbed SendWorldPacket.
    public struct PeerHandle
    {
        public int id;
        public PeerHandle(int id) { this.id = id; }
    }

    // The transport's per-datagram outcome, reduced to the members the authority's per-consumer
    // delivery reads (product: src/EtgMultiplayerTransport.cs).
    public enum SendResult
    {
        Sent,
        BufferConsumed,
        WouldBlock,
        NotConnected,
        InvalidPacket,
        Dropped
    }

    public partial class EtgMultiplayerPlugin
    {
        private void RunWithFriendlyGoopAuthor(Action action) { if (action != null) action(); }
        // --- fixture boundaries (Unity/native/session), never product logic ------------------
        // Pinned by the runner against src/EtgMultiplayerIdentity.cs (:24 ProtocolRevision =
        // WireProtocol.Revision) and src/EtgMultiplayerProtocol.cs.  The product reads the revision at
        // runtime; this stub only has to agree with it, and the runner FAILS honestly if it does not
        // (2026-10-13: the shared tree moved WireProtocol.Revision 131 -> 132; 2026-10-20 the #207
        // batch moved it 132 -> 133 for the new additive 0xC4 channel, so this constant was re-frozen
        // to 133).
        // #246: protocol Revision 135 (hybrid source clock; 0x77 header 24B / 0x30 header 16B).
        // #247: Revision 137 (hybrid-player-linear; 0x77 cadence/continuation semantics, wire shape unchanged).
        // #260: 不写当前值——runner 编译前从 src/EtgMultiplayerProtocol.cs 读真源 Revision，并整段替换
        // 下面唯一锚点；锚缺失/重复/改写不精确/副本 pin≠真源时 :882-883 pinProblems 与 :924 WIRE_PIN 照旧报红。
#if INSTALLED_PICKUP_FIXTURE
        private CompatPickupWireMap pickupWireMap
        {
            get { return InstalledPickupFixture.Build(new List<PickupObject>(PickupObjectDatabase.Items.Values).ToArray()); }
        }
#endif
        private const byte ProtocolRevision = /*REVISION*/137;
        private bool sessionStarted = true;
        private bool clientMode = true;
        private byte mySlot = 2;
        private PeerHandle manualPeer = new PeerHandle(7);
        private bool hasManualPeer = true;
        private bool HasManualPeer { get { return hasManualPeer; } }
        private bool ClientRecoveryBlocked { get { return false; } }
        private bool recoveryRuntimeEnabled = true;
        private uint durableActiveItemOrdinal = uint.MaxValue;
        private int ordinalReservationChecks;
        private uint DurableActiveItemOrdinal() { ordinalReservationChecks++; return durableActiveItemOrdinal; }
        public int TestOrdinalReservationChecks { get { return ordinalReservationChecks; } }
        public void TestSetOrdinalReservation(bool enabled, uint reservedThrough)
        { recoveryRuntimeEnabled = enabled; durableActiveItemOrdinal = reservedThrough; }
        private bool IsClient { get { return clientMode; } }
        private readonly List<byte[]> sentWorldPackets = new List<byte[]>();
        private readonly List<float> sentWorldPacketTimes = new List<float>();
        private readonly List<SendResult> requestSendResults = new List<SendResult>();
        private readonly List<byte[]> admittedRequests = new List<byte[]>();
        private int refusedRequestsRemaining;
        private readonly List<byte[]> sentReceipts = new List<byte[]>();
        private readonly List<int> receiptWorldHalves = new List<int>();
        private readonly List<byte[]> broadcastAnswers = new List<byte[]>();
        private readonly List<string> fixtureLog = new List<string>();
        private Vector2 lastAppliedDestination;
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            // A receipt is the initiator confirming a result; it is not a request, and the index-based
            // accessors below only ever mean "the n-th request this process sent".
            if (packet != null && packet.Length > ActiveItemRequestFlagsOffset && packet[4] == MsgActiveItemUse
                && (packet[ActiveItemRequestFlagsOffset] & 0x80) != 0)
            {
                sentReceipts.Add(packet);
                receiptWorldHalves.Add((int)activeItemEscapeApplied + (int)activeItemHealApplied);
                return;
            }
            sentWorldPackets.Add(packet);
            sentWorldPacketTimes.Add(Time.unscaledTime);
            if (refusedRequestsRemaining > 0)
            {
                refusedRequestsRemaining--;
                requestSendResults.Add(SendResult.WouldBlock);
                return;
            }
            requestSendResults.Add(SendResult.Sent);
            admittedRequests.Add(packet);
        }
        private void BroadcastWorldPacket(byte[] packet) { broadcastAnswers.Add(packet); }
        // C11: a recorded outcome is delivered per consumer, so this stub mirrors the product's per-peer
        // send - it records the datagram (the index-based accessors count delivered answers, not attempts)
        // and can refuse one slot on demand, which is the `WouldBlock` recovery case.
        private readonly List<int> wouldBlockSlots = new List<int>();
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target)
        {
            Peer peer;
            if (peers.TryGetValue(target, out peer) && peer != null
                && wouldBlockSlots.Contains(peer.assignedSlot))
            {
                wouldBlockSlots.Remove(peer.assignedSlot);
                return SendResult.WouldBlock;
            }
            broadcastAnswers.Add(packet);
            return SendResult.Sent;
        }
        private void LogBoth(string message) { fixtureLog.Add(message); }
        // C14: the escape and rope halves are the product's own helpers now (extracted, not stand-ins).
        // The only seam left is the world they land in: "not ready" makes the next local application
        // arrive before there is anywhere to move the body.

        // --- C10 host-side fixture boundaries -------------------------------------------------
        // The authority's own result path is the product's (`HandleActiveItemUse` -> real preflight ->
        // the answer the product encodes); these are the session/native surfaces it reads.
        private bool hosting = true;
        private uint sessionEpoch = 1;
        private const byte EnvironmentAckUnknown = 2;
        private void SendEnvironmentAck(PeerHandle target, byte status, uint txn, int id, float value) { }
        private byte TryExecuteHostCheeseEat(int id, int slot, bool allowPendingGrace) { throw new NotSupportedException(); }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        // Drill world/member state is an explicit boundary. None of the authority cases starts a Drill.
        private sealed class DrillTransitionContext
        {
            public RoomHandler Source;
            public bool LocalEntered;
            public Vector2 OriginalChestPosition;
        }
        private readonly Dictionary<int, DrillTransitionContext> drillHostRooms = new Dictionary<int, DrillTransitionContext>();
        private readonly Dictionary<int, DrillTransitionContext> drillClientRooms = new Dictionary<int, DrillTransitionContext>();
        // Drill request state is projected with the authority; only world execution is stubbed.
        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.Room; }
        private void StartRequestedDrill(PaydayDrillItem item, Chest chest)
        {
            throw new NotSupportedException("Drill world execution is outside this authority fixture.");
        }
        // The real roster the product reads to tell "this seat is still held by a live participant" from
        // "the connection is gone": an explicit departure removes the entry, a timed-out connection keeps
        // it while the session runs (src/EtgMultiplayerSession.cs:891-896/1053 vs :871).
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private sealed class Peer
        {
            public int assignedSlot;
            public Guid incarnationId;
            public RoomHandler Room;
        }
        private readonly Dictionary<int, Vector2> coopPositions = new Dictionary<int, Vector2>();
        private bool TryCoopPosition(int slot, out Vector2 position)
        {
            return coopPositions.TryGetValue(slot, out position);
        }
        // The world half of an escape is a native coroutine (projectile clear + room reset); this suite
        // does not claim to run it.  It is a boundary, and the failure seam below is how the "effect
        // threw after doing part of its work" case is produced deterministically.
        private IEnumerator HostEscapeWorldHalf(RoomHandler from, RoomHandler to, int slot, uint ordinal,
            Action onArrived = null)
        {
            yield return null;
            Peer owner;
            if (!TryPeerBySlot(slot, out owner)) yield break;
            Dictionary<uint, ActiveItemAnswer> answers;
            ActiveItemAnswer answer;
            while (activeItemAnswers.TryGetValue(owner.incarnationId, out answers)
                && answers.TryGetValue(ordinal, out answer))
            {
                if (answer.ownerAcked) { answer.escapeWorldPending = false; yield break; }
                yield return null;
            }
        }
        private RoomHandler CreateTeleporterEyeRoom() { throw new NotSupportedException("Eye room outside legacy authority fixture"); }
#if !ACTIVE_ITEM_TELEFRAG
        private IEnumerator TeleporterRemoteTelefrag(TeleporterPrototypeItem item, RoomHandler room, int slot, uint ordinal, bool allEnemies)
        {
            throw new NotSupportedException("Telefrag outside legacy authority fixture");
        }
#endif
        private void PlayRemoteTeleporterEffect(
#if INSTALLED_PICKUP_FIXTURE
            TeleporterPrototypeItem item,
#endif
            PlayerController player) { throw new NotSupportedException("Beam outside legacy authority fixture"); }
        private IEnumerator EnterRemoteTeleporterEye(PlayerController player, RoomHandler room)
        {
            throw new NotSupportedException("Eye entry outside legacy authority fixture");
        }
        private bool failNextExecution;
        public static EtgMultiplayerPlugin Instance;
#if ACTIVE_ITEM_AUTHORITY_BOUNDARY
        private Guid EnsureLocalIncarnation()
        {
            return new Guid("00000000-0000-0000-0000-000000000099");
        }
#endif
        private sealed class ScheduledRoutine
        {
            public IEnumerator Routine;
            public float Due;
        }
        private readonly List<ScheduledRoutine> fixtureRoutines = new List<ScheduledRoutine>();
        private float fixtureSeconds;
        private void ResumeFixtureCoroutine(ScheduledRoutine scheduled)
        {
            Instance = this;
            if (!scheduled.Routine.MoveNext()) { fixtureRoutines.Remove(scheduled); return; }
            WaitForSeconds delay = scheduled.Routine.Current as WaitForSeconds;
            scheduled.Due = fixtureSeconds + (delay == null ? 0f : delay.Seconds);
        }
        private void StartCoroutine(IEnumerator routine)
        {
            if (failNextExecution)
            {
                failNextExecution = false;
                throw new InvalidOperationException("fixture-induced failure inside the authority's effect");
            }
            ScheduledRoutine scheduled = new ScheduledRoutine { Routine = routine };
            fixtureRoutines.Add(scheduled);
            ResumeFixtureCoroutine(scheduled);
        }
        public void TestStartMovement(PlayerController player, IEnumerator movement)
        {
            TeleporterMovementStarted(player, movement);
            StartCoroutine(movement);
        }
        public void TestAdvanceCoroutines(float seconds)
        {
            float until = fixtureSeconds + seconds;
            do
            {
                fixtureSeconds = Math.Min(until, fixtureSeconds + .01f);
                foreach (ScheduledRoutine scheduled in fixtureRoutines.ToArray())
                    if (scheduled.Due <= fixtureSeconds) ResumeFixtureCoroutine(scheduled);
            } while (fixtureSeconds < until);
        }
        // ---- members the extracted authority method reads but that are declared in other partial
        // files of the plugin.  They are state, not behaviour: nothing here decides anything.
        private int applyingEffectSlot;
        private string applyingEffectCause = "none";
        private int effectCauseSlot;
        private float effectCauseUntil;
        private const float EffectCauseSeconds = 4f;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private int hostFloorCounter;
        private const string EnvironmentTableSpawn = "env-table";
        private int corpseBlasts;
        private int corpseBlastFx;
        // ---- native world actions of the authority's own branches.  Creating the room object and
        // exploding the corpses are the game's own work; this suite records that the decision was taken
        // and returns a deterministic object, and says so instead of pretending they ran.
        private int ExplodeCorpsesInRoom(CorpseExplodeActiveItem blast, Vector2 origin, int slot, byte requestFlags)
        {
            corpseBlasts++;
            return 1;
        }
        private void SendCorpseBlastFx(int itemId) { corpseBlastFx++; }
        private string TableId(FlippableCover cover) { return "table-" + cover.name; }
        private FlippableCover SpawnFoldingTableAuthoritative(Vector2 cell, FoldingTableItem item = null)
        {
            FlippableCover cover = new FlippableCover();
            cover.transform.position = new Vector3(cell.x, cell.y, 0f);
            return cover;
        }
        private IEnumerator HostRadialControl(AIActor actor, float inTime, float holdTime, float outTime,
            float maxTimeModifier)
        {
            yield break;
        }
        private IEnumerator RadialSlowProgram(AIActor actor, float inTime, float holdTime, float outTime,
            float maxTimeModifier)
        {
            throw new NotSupportedException("Radial slow execution outside authority fixture");
        }
        // The profile table is a native-family boundary; the reach rule is now extracted too so the
        // rejection tests traverse the product's own finite-distance check.
        private bool IsManagedActiveProfile(PlayerItem item, byte profile)
        {
            return (item is TeleporterPrototypeItem && profile == ActiveProfileEscape)
                || (item is HealPlayerItem && profile == ActiveProfileHeal)
                || (item is ActiveShieldItem && profile == ActiveProfileShield
                    && ((ActiveShieldItem)item).MaxShieldTime > 0f)
                // The strike's own half is pure presentation, and it is the one managed profile whose
                // effect every receiving process shows locally (C13-A).
                || (item is TargetedAttackPlayerItem && profile == ActiveProfileStrike)
                || (item is TargetedAttackPlayerItem && profile == ActiveProfileGoopCircle
                    && ((TargetedAttackPlayerItem)item).doesGoop)
                || (item is TeleporterPrototypeItem && profile == ActiveProfileEscapeRope)
                // Profile 9: the room object's own placement rule, run on the authority.
                || (item is FoldingTableItem && profile == ActiveProfileRoomObject);
        }
        private bool ExecuteCookieRevival(Vector2 origin, int initiator)
        {
            throw new NotSupportedException("Cookie revival is outside this authority fixture.");
        }
        private string RopeRefusalReason(RoomHandler from) { return null; }
        // Profile 10's shop route: this suite resolves it to the one other room on the
        // fixture's floor, so the answer's point is the room's own base position and provably not the
        // request's point (src line: the rope answer carries activeItemRopeAuthorityRoom).
        private RoomHandler ResolveRopeDestination(GameManager gm, RoomHandler from)
        {
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;
            RoomHandler pick = null;
            foreach (RoomHandler room in gm.Dungeon.data.rooms)
            {
                if (room == null || room == from) continue;
                pick = room;
            }
            if (pick != null) activeEffectsState.activeUseLedger.ChooseRopeRule("shop");
            return pick;
        }



        private IEnumerator HostRopeWorldHalf(RoomHandler from, RoomHandler to, int slot, uint ordinal)
        {
            yield break;
        }
        public float TestRopeDestinationX { get { return activeItemRopeAppliedRoom.x; } }
        public float TestRopeDestinationY { get { return activeItemRopeAppliedRoom.y; } }
        // Profile 8's own spawn prefab comes from this process's copy of the item; this suite drives
        // profile 7, and the profile-8 branch only has to compile and stay unreachable here.
        private GameObject SummonEntityPrefab(SpawnObjectPlayerItem item) { return null; }
        // --- test seams (fixture side; the product members above stay untouched) --------------
        public void TestConfigureClient(int slot)
        {
            clientMode = true;
            sessionStarted = true;
            mySlot = (byte)slot;
            hasManualPeer = true;
        }
        public void TestDisconnect() { hasManualPeer = false; }
        public uint TestSubmit(PlayerItem item, byte profile, Vector2 point)
        {
            return SubmitActiveProfile(item, profile, point);
        }
        public uint TestSubmit(PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect, byte flags = 0)
        {
            return SubmitActiveProfile(item, profile, point, replacedLocalEffect, flags);
        }
        public byte[] TestBuildAnswer(int slot, int itemId, uint ordinal, byte profile, Vector2 point, byte result, byte reason)
        {
            return BuildActiveItemUsedPacket(slot, itemId, ordinal, profile, point, result, reason);
        }
        // Queues the request the way SubmitActiveProfile leaves it: one attempt already sent and
        // the first retransmission due immediately.
        public void TestQueuePending(int itemId, uint ordinal, byte profile, float px, float py)
        {
            PendingActiveItemRequest pending = new PendingActiveItemRequest();
            pending.itemId = itemId;
            pending.ordinal = ordinal;
            pending.profile = profile;
            pending.point = new Vector2(px, py);
            pending.flags = 0;
            pending.attempts = 1;
            pending.nextAttemptAt = 0f;
            pending.deadline = Time.unscaledTime + 100f;
            activeItemPending.Add(pending);
        }
        public int TestPendingCount { get { return activeItemPending.Count; } }
        public object TestOnlyPendingIdentity { get { return activeItemPending.Count == 1 ? activeItemPending[0] : null; } }
        // Out-of-range reads report -1 instead of throwing: a failing case must fail on its own
        // assertion, not take the whole fixture down (the red phase is exactly that situation).
        public int TestPendingItemId(int index)
        {
            return index >= 0 && index < activeItemPending.Count ? activeItemPending[index].itemId : -1;
        }
        public uint TestPendingOrdinal(int index)
        {
            return index >= 0 && index < activeItemPending.Count ? activeItemPending[index].ordinal : 0u;
        }
        public byte TestPendingProfile(int index)
        {
            return index >= 0 && index < activeItemPending.Count ? activeItemPending[index].profile : (byte)0;
        }
        public int TestPendingAttempts(int index)
        {
            return index >= 0 && index < activeItemPending.Count ? activeItemPending[index].attempts : -1;
        }
        public int TestSentRequests { get { return sentWorldPackets.Count; } }
        public int TestAdmittedRequests { get { return admittedRequests.Count; } }
        public void TestRefuseNextRequests(int count) { refusedRequestsRemaining = count; }
        public SendResult TestRequestSendResult(int index)
        {
            return index >= 0 && index < requestSendResults.Count ? requestSendResults[index] : SendResult.InvalidPacket;
        }
        public byte[] TestAdmittedRequest(int index)
        {
            return index >= 0 && index < admittedRequests.Count ? admittedRequests[index] : null;
        }
        public bool TestHasPending(uint ordinal)
        {
            foreach (PendingActiveItemRequest pending in activeItemPending)
                if (pending.ordinal == ordinal) return true;
            return false;
        }
        public int TestBroadcastAnswers { get { return broadcastAnswers.Count; } }
        public byte[] TestLastAnswer(int index)
        {
            return broadcastAnswers[broadcastAnswers.Count - 1 - index];
        }
        public long TestHealApplied { get { return activeItemHealApplied; } }
        public float TestHealAmountLast { get { return activeItemHealAmountLast; } }
        public int TestEscapeWorldHalves { get { return (int)activeItemEscapeApplied; } }
        public int TestRopeWorldHalves { get { return (int)activeItemRopeApplied; } }
        public int TestTeleports { get { GameManager gm = GameManager.Instance; return gm != null && gm.PrimaryPlayer != null ? gm.PrimaryPlayer.teleports : 0; } }
        public float TestLastTeleportX { get { GameManager gm = GameManager.Instance; return gm != null && gm.PrimaryPlayer != null ? gm.PrimaryPlayer.lastTeleport.x : 0f; } }
        public float TestLastTeleportY { get { GameManager gm = GameManager.Instance; return gm != null && gm.PrimaryPlayer != null ? gm.PrimaryPlayer.lastTeleport.y : 0f; } }
        public string TestAccepted { get { return activeItemUseLastAccepted; } }
        public bool TestHasLog(string fragment)
        {
            for (int i = 0; i < fixtureLog.Count; i++)
                if (fixtureLog[i].IndexOf(fragment, StringComparison.Ordinal) >= 0) return true;
            return false;
        }
        public void TestClearTransports()
        {
            sentWorldPackets.Clear();
            sentWorldPacketTimes.Clear();
            requestSendResults.Clear();
            admittedRequests.Clear();
            broadcastAnswers.Clear();
            fixtureLog.Clear();
        }
        // One answer exactly as the authority broadcasts it, then handed to the receiving side the
        // way the wire does: the real SendActiveItemUsed builds the 28-byte datagram, so the byte
        // layout under test is the product's own, and HandleActiveItemUsed consumes that same packet.
        public void TestDeliverExecutedAnswer(int slot, int itemId, uint ordinal, byte profile, float px, float py)
        {
            SendActiveItemUsed(slot, itemId, ordinal, profile, new Vector2(px, py),
                ActiveItemResultExecuted, ActiveItemReasonNone);
            TestReceive(broadcastAnswers[broadcastAnswers.Count - 1]);
        }
        public void TestDeliverRejectedAnswer(int slot, int itemId, uint ordinal, byte profile, byte reason)
        {
            SendActiveItemUsed(slot, itemId, ordinal, profile, new Vector2(0f, 0f),
                ActiveItemResultRejected, reason);
            HandleActiveItemUsed(broadcastAnswers[broadcastAnswers.Count - 1]);
        }
        public void TestReceive(byte[] packet)
        {
            TestReceiveWithoutAdvancing(packet);
            TestAdvanceCoroutines(1.51f);
        }
        public void TestReceiveWithoutAdvancing(byte[] packet) { Instance = this; HandleActiveItemUsed(packet); }
        public void TestTickRequests(float dt, float now)
        {
            Time.unscaledTime = now;
            TickActiveItemRequests(dt);
        }
        // Legacy cases supply an ordinal and a long deadline but use the real send member.
        // Issue #911 below uses TestSubmit instead, including the product's real six-second deadline.
        public uint TestQueuePendingViaRealSend(int itemId, uint ordinal, byte profile, float px, float py,
            byte flags = 0)
        {
            PendingActiveItemRequest pending = new PendingActiveItemRequest();
            pending.itemId = itemId;
            pending.ordinal = ordinal;
            pending.profile = profile;
            pending.point = new Vector2(px, py);
            pending.flags = flags;
            pending.nextAttemptAt = 0f;
            pending.deadline = Time.unscaledTime + 100f;
            activeItemPending.Add(pending);
            SendActiveItemRequest(pending);
            return pending.ordinal;
        }
        public byte[] TestLastRequestBytes { get { return lastActiveItemRequestPacket; } }
        // Out-of-range reads report null instead of throwing, for the same reason as the accessors
        // above: a failing case must fail on its own assertion, not take the whole fixture down.
        public byte[] TestSentRequestPacket(int index)
        {
            return index >= 0 && index < sentWorldPackets.Count ? sentWorldPackets[index] : null;
        }
        public float TestSentRequestTime(int index)
        {
            return index >= 0 && index < sentWorldPacketTimes.Count ? sentWorldPacketTimes[index] : -1f;
        }
        public long TestSentReceipts { get { return sentReceipts.Count; } }
        public byte[] TestSentReceiptPacket(int index)
        {
            return index >= 0 && index < sentReceipts.Count ? sentReceipts[index] : null;
        }
        public long TestHealAppliedKeys { get { return activeItemHealAppliedKeys.Count; } }

        // --- C10 host-side seams --------------------------------------------------------------
        public void TestConfigureHost(int slot, string incarnation)
        {
            hosting = true;
            clientMode = false;
            sessionStarted = true;
            mySlot = 0;
            peers.Clear();
            Peer peer = new Peer();
            peer.assignedSlot = slot;
            peer.incarnationId = new Guid(incarnation);
            peers[new PeerHandle(7)] = peer;
            activeItemAnswers.Clear();
            activeItemAnswerOrder.Clear();
            activeItemAnswerIncarnation.Clear();
            FixtureClearRetirement();
            activeItemNextAllowed.Clear();
            pendingEscapeFrom = null;
            pendingEscapeTo = null;
        }
        public void TestRebindHostSlot(string incarnation)
        {
            Peer peer = peers[new PeerHandle(7)];
            peer.incarnationId = new Guid(incarnation);
        }
        public void TestRefreshHostBinding()
        {
            Peer peer = peers[new PeerHandle(7)];
            ActiveItemAnswerTable(peer.assignedSlot, peer.incarnationId);
        }
        public void TestCoopPosition(int slot, float x, float y) { coopPositions[slot] = new Vector2(x, y); }
        // The real request packet goes into the real host-side handler; the return is how many answers
        // the authority produced (zero means it answered nothing at all).
        public int TestHostRequest(byte[] packet)
        {
            return TestHostRequestFrom(7, packet);
        }
        // A receipt from a shared consumer arrives on that consumer's own connection, so the sender's
        // slot comes from the transport peer, never from the claim inside the packet.
        public int TestHostRequestFrom(int handle, byte[] packet)
        {
            if (packet == null) return 0;
            int before = broadcastAnswers.Count;
            HandleActiveItemUse(packet, new PeerHandle(handle));
            TestAdvanceCoroutines(0f);
            return broadcastAnswers.Count - before;
        }
        public byte[] TestAnswerAt(int index)
        {
            return index >= 0 && index < broadcastAnswers.Count ? broadcastAnswers[index] : null;
        }
        public void TestFailNextExecution() { failNextExecution = true; }
        // The real product reset drops the floor's answers, receipts and retirement state together.
        public void TestClearAnswerRecord()
        {
            ClearActiveItemState();
        }
        // Inspect actual owner storage only for test diagnostics, including orphan bits after reset.
        // Historical fixtures predate the state holder and keep these dictionaries on the plugin.
        private object FixtureRetirementOwner()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var owner = typeof(EtgMultiplayerPlugin).GetField("activeEffectsState", flags);
            return owner == null ? (object)this : owner.GetValue(this);
        }
        private Dictionary<int,T> FixtureRetirementMap<T>(string field)
        {
            object owner = FixtureRetirementOwner();
            return (Dictionary<int,T>)owner.GetType().GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(owner);
        }
        private void FixtureClearRetirement()
        {
            object owner = FixtureRetirementOwner();
            var clear = owner.GetType().GetMethod("ClearActiveItemRetirement", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (clear != null) { clear.Invoke(owner, null); return; }
            FixtureRetirementMap<uint>("activeItemWatermarks").Clear();
#if ACTIVE_ITEM_RETIREMENT_WINDOW
            FixtureRetirementMap<ulong>("activeItemRetiredBits").Clear();
#endif
        }
        public int TestWatermarkSlots { get { return FixtureRetirementMap<uint>("activeItemWatermarks").Count; } }
        public uint TestWatermark(int slot)
        {
            uint watermark;
            return FixtureRetirementMap<uint>("activeItemWatermarks").TryGetValue(slot, out watermark) ? watermark : 0;
        }
        public int TestRetiredSlots
        {
            get
            {
#if ACTIVE_ITEM_RETIREMENT_WINDOW
                return FixtureRetirementMap<ulong>("activeItemRetiredBits").Count;
#else
                return 0;
#endif
            }
        }
        public long TestReplays { get { return activeItemUseReplays; } }
        public long TestUnprovenReplay { get { return activeItemUseUnprovenReplay; } }
        public long TestMismatchedReplay { get { return activeItemUseMismatchedReplay; } }
        public long TestUnknown { get { return activeItemUseUnknown; } }
        // R11 result contract.
        public long TestDeferred { get { return activeItemUseDeferred; } }
        public long TestDeferredAnswers { get { return activeItemUseDeferredAnswers; } }
        public long TestIndeterminate { get { return activeItemUseIndeterminate; } }
        public long TestIndeterminateAnswers { get { return activeItemUseIndeterminateAnswers; } }
        public long TestConflicts { get { return activeItemUseConflicts; } }
        public long TestConfirmed { get { return activeItemAnswerConfirmed; } }
        public long TestResends { get { return activeItemAnswerResends; } }
        public long TestConfirmationsSent { get { return activeItemAnswerConfirmationsSent; } }
        // C11: the delivery/confirmation half of the result contract.
        public long TestAnswerWouldBlock { get { return activeItemAnswerWouldBlock; } }
        public long TestAckRejected { get { return activeItemAckRejected; } }
        public long TestAcknowledgements { get { return activeItemAnswerAcknowledgements; } }
        public long TestReacks { get { return activeItemAnswerReacks; } }
        public long TestAckReclaims { get { return activeItemAckReclaims; } }
        public void TestWouldBlockSlotOnce(int slot) { wouldBlockSlots.Add(slot); }
        public void TestAddConsumerPeer(int handle, int slot, string incarnation)
        {
            Peer peer = new Peer();
            peer.assignedSlot = slot;
            peer.incarnationId = new Guid(incarnation);
            peers[new PeerHandle(handle)] = peer;
        }
        // The initiator's receipt ring moves with the world, exactly like the authority's records.
        public void TestClearAckRing()
        {
            activeItemAckPackets.Clear();
            activeItemAckOrder.Clear();
        }
        // C12: the real host tick (TickActiveItemRequests) is the recovery driver, and the receipts this
        // process sends are stamped with how much local world work had already happened at that moment.
        public void TestHostTick() { TickActiveItemRequests(0.016f); }
        public void TestRemoveConsumerPeer(int handle) { peers.Remove(new PeerHandle(handle)); }
        // A seat that is still held (a live participant) but whose socket dropped: the roster keeps it.
        public void TestSeatHoldsSlot(int slot, string incarnation)
        {
            Peer seat = new Peer();
            seat.assignedSlot = slot;
            seat.incarnationId = new Guid(incarnation);
            participants[new Guid(incarnation)] = seat;
        }
        // An explicit departure: the roster entry goes away, so the seat is provably gone for good.
        public void TestReleaseSeat(int slot)
        {
            List<Guid> dropped = new List<Guid>();
            foreach (KeyValuePair<Guid, Peer> pair in participants)
            {
                if (pair.Value != null && pair.Value.assignedSlot == slot) dropped.Add(pair.Key);
            }
            foreach (Guid identity in dropped) participants.Remove(identity);
            List<PeerHandle> gone = new List<PeerHandle>();
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                if (pair.Value != null && pair.Value.assignedSlot == slot) gone.Add(pair.Key);
            }
            foreach (PeerHandle handle in gone) peers.Remove(handle);
        }
        public int TestParticipantCount { get { return participants.Count; } }
        public long TestPresentationPlayed { get { return activeItemPresentationPlayed; } }
        public long TestPresentationFailed { get { return activeItemPresentationFailed; } }
        public long TestStrikeSuppressed { get { return activeItemStrikeSuppressed; } }
        public long TestUnresolved { get { return activeItemUseUnresolved; } }
        public long TestStaleIdentity { get { return activeItemAnswerStaleIdentity; } }
        public int TestInstantiations { get { return UnityEngine.Object.instantiations; } }
        public void TestWorldNotReadyOnce() { GameManager.worldNotReadyOnce = true; }
        
        public void TestFailNextInstantiate() { UnityEngine.Object.failNextInstantiate = true; }
        // A build in which this item's presentation asset cannot exist on this process: the result is
        // then a semantic terminal rather than something a retry could ever land.
        public void TestClearStrikeAsset(int itemId)
        {
            foreach (PickupObject entry in PickupObjectDatabase.Items.Values)
            {
                TargetedAttackPlayerItem strike = entry as TargetedAttackPlayerItem;
                if (strike != null && strike.PickupObjectId == itemId) strike.strikeExplosionData = null;
            }
        }
        public void TestRebindConsumer(int handle, string incarnation)
        {
            Peer peer = peers[new PeerHandle(handle)];
            peer.incarnationId = new Guid(incarnation);
        }
        public int TestAnswerCountFor(uint ordinal)
        {
            int count = 0;
            foreach (byte[] answer in broadcastAnswers)
            {
                if (answer != null && answer.Length > 20 && BitConverter.ToUInt32(answer, 12) == ordinal)
                    count++;
            }
            return count;
        }
        public int TestReceiptWorldHalves(int index)
        {
            return index >= 0 && index < receiptWorldHalves.Count ? receiptWorldHalves[index] : -1;
        }
        public int TestAnswerConsumers(int index)
        {
            ActiveItemAnswer entry;
            return broadcastAnswers.Count > 0 && TryLastRecordedAnswer(index, out entry)
                ? entry.consumers.Count : -1;
        }
        private bool TryLastRecordedAnswer(int index, out ActiveItemAnswer entry)
        {
            entry = null;
            foreach (Dictionary<uint, ActiveItemAnswer> table in activeItemAnswers.Values)
            {
                foreach (KeyValuePair<uint, ActiveItemAnswer> pair in table)
                {
                    if (index-- == 0) { entry = pair.Value; return true; }
                }
            }
            return false;
        }
        public long TestAnswerEvicted { get { return activeItemAnswerEvicted; } }
        public long TestSlotRebinds { get { return activeItemAnswerSlotRebinds; } }
        public long TestExecutedCount { get { return activeItemUseExecuted; } }
        public long TestStrikeAccepted { get { return activeItemStrikeAccepted; } }
        public long TestGoopAccepted { get { return activeItemGoopCircleAccepted; } }
        public long TestAcceptedCount { get { return activeItemUseAccepted; } }
        public long TestInvalid { get { return activeItemUseInvalid; } }
        public string TestLastReject { get { return activeItemUseLastReject; } }
        public long TestEscAcceptedCount { get { return activeItemEscapeAccepted; } }
        public int TestAnswerCacheSize
        {
            get
            {
                int count = 0;
                foreach (Dictionary<uint, ActiveItemAnswer> table in activeItemAnswers.Values) count += table.Count;
                return count;
            }
        }
        public float TestEscapeAuthorityX { get { return activeItemEscapeAuthorityRoom.x; } }
        public float TestEscapeAuthorityY { get { return activeItemEscapeAuthorityRoom.y; } }
        public float TestEscapeDestinationX { get { return activeItemEscapeAppliedRoom.x; } }
        public float TestEscapeDestinationY { get { return activeItemEscapeAppliedRoom.y; } }
        public float TestShieldUntil(int slot) { return activeItemShieldUntil[slot].until; }
    }
}

public static class ActiveItemAuthorityTest
{
    private static int checks;
    private static int failures;
    private static readonly List<string> failedNames = new List<string>();

    private static void Diag(string text) { Console.WriteLine("DIAG " + text); }

    private static void Check(string name, bool ok)
    {
        checks++;
        if (ok) { Console.WriteLine("PASS " + name); return; }
        failures++;
        failedNames.Add(name);
        Console.WriteLine("FAIL " + name);
    }

    private static EtgMultiplayer.EtgMultiplayerPlugin NewClient(int slot)
    {
        PickupObjectDatabase.Items.Clear();
        HealPlayerItem heal = new HealPlayerItem();
        heal.PickupObjectId = 447;
        heal.healingAmount = 1000f;
        PickupObjectDatabase.Items[447] = heal;
        HealPlayerItem other = new HealPlayerItem();
        other.PickupObjectId = 448;
        other.healingAmount = 500f;
        PickupObjectDatabase.Items[448] = other;
        TargetedAttackPlayerItem strike = new TargetedAttackPlayerItem();
        strike.PickupObjectId = 449;
        PickupObjectDatabase.Items[449] = strike;
        TargetedAttackPlayerItem nuke = new TargetedAttackPlayerItem();
        nuke.PickupObjectId = 443;
        nuke.doesStrike = true;
        nuke.strikeExplosionData.damage = 200f;
        nuke.doesGoop = true;
        nuke.goopRadius = 8f;
        PickupObjectDatabase.Items[443] = nuke;
        // Profile 9 in both shapes: one whose own prefab can be placed, and one whose prefab field is
        // empty in this build (the authority's own branch refuses it after the preflight accepted).
        FoldingTableItem table = new FoldingTableItem();
        table.PickupObjectId = 451;
        PickupObjectDatabase.Items[451] = table;
        FoldingTableItem emptyTable = new FoldingTableItem();
        emptyTable.PickupObjectId = 452;
        emptyTable.TableToSpawn = null;
        PickupObjectDatabase.Items[452] = emptyTable;
        GameManager.Instance = new GameManager();
        GameManager.Instance.PrimaryPlayer = new PlayerController();
        GameManager.Instance.PrimaryPlayer.healthHaver.Health = 0f;
        GameManager.Instance.PrimaryPlayer.healthHaver.IsAlive = true;
        UnityEngine.Time.unscaledTime = 10f;
        BraveTime.ScaledTimeSinceStartup = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        plugin.TestConfigureClient(slot);
        plugin.TestClearTransports();
        return plugin;
    }

    private static byte PacketItem(EtgMultiplayer.EtgMultiplayerPlugin plugin, int index)
    {
        return plugin.TestLastAnswer(index)[5];
    }

    // The initiator slot byte of the answer under test: the same byte the authority writes from the
    // activation's owner (SendActiveItemUsed, packet[25]).
    private static int AnswerOwnerSlot(EtgMultiplayer.EtgMultiplayerPlugin plugin, int index)
    {
        return plugin.TestLastAnswer(index)[25];
    }

    private static bool SameBytes(byte[] left, byte[] right)
    {
        if (left == null || right == null || left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
        return true;
    }

    private static void OtherSlotAnswerMustNotClearThisPending()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 1, 6, 5f, 6f);
        Check("pending-queued", plugin.TestPendingCount == 1);
        // Slot 3 uses the same item as its own first activation: the answer is broadcast, and the
        // ordinals of two peers really do start at one on both sides.
        plugin.TestDeliverExecutedAnswer(3, 447, 1, 6, 50f, 60f);
        Check("answer-names-its-owner-slot", AnswerOwnerSlot(plugin, 0) == 3);
        Check("other-slot-answer-keeps-this-pending", plugin.TestPendingCount == 1);
        Check("other-slot-answer-keeps-request-identity",
            plugin.TestPendingCount == 1 && plugin.TestPendingItemId(0) == 447
            && plugin.TestPendingOrdinal(0) == 1 && plugin.TestPendingProfile(0) == 6);
        // The consequence: the owner keeps retransmitting, which is what makes a lost request
        // recoverable at all.
        plugin.TestTickRequests(0.1f, 10.1f);
        Check("other-slot-answer-keeps-retransmitting", plugin.TestSentRequests == 1);
        Check("other-slot-answer-does-not-touch-this-pendings-attempts", plugin.TestPendingAttempts(0) == 2);
    }

    private static void OtherItemAnswerMustNotClearThisPending()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 1, 6, 5f, 6f);
        plugin.TestDeliverExecutedAnswer(3, 448, 1, 6, 50f, 60f);
        Check("other-item-answer-keeps-pending", plugin.TestPendingCount == 1);
    }

    private static void OwnSlotAnswerClearsThisPendingExactlyOnce()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 1, 6, 5f, 6f);
        plugin.TestDeliverExecutedAnswer(2, 447, 1, 6, 50f, 60f);
        Check("own-slot-answer-clears-pending", plugin.TestPendingCount == 0);
        plugin.TestTickRequests(0.1f, 10.1f);
        Check("cleared-pending-is-not-retransmitted", plugin.TestSentRequests == 0);
        Check("own-slot-answer-records-the-accepted-point",
            plugin.TestAccepted.IndexOf("slot=2", StringComparison.Ordinal) >= 0
            && plugin.TestAccepted.IndexOf("point=(50, 60)", StringComparison.Ordinal) >= 0);
    }

    private static void HealStillAppliesOncePerActivationOnEveryProcess()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 1, 6, 5f, 6f);
        plugin.TestDeliverExecutedAnswer(3, 447, 1, 6, 50f, 60f);
        Check("other-slot-heal-applies-to-this-process", plugin.TestHealApplied == 1);
        Check("other-slot-heal-amount-is-the-items-own",
            Math.Abs(plugin.TestHealAmountLast - 1000f) < 0.001f);
        Check("other-slot-heal-reaches-this-body",
            Math.Abs(GameManager.Instance.PrimaryPlayer.healthHaver.healed - 1000f) < 0.001f);
        // A duplicate of the same activation must not heal twice: the key is (initiator, ordinal).
        plugin.TestDeliverExecutedAnswer(3, 447, 1, 6, 50f, 60f);
        Check("duplicate-heal-answer-does-not-heal-twice", plugin.TestHealApplied == 1);
        Check("duplicate-heal-does-not-touch-the-body-again",
            Math.Abs(GameManager.Instance.PrimaryPlayer.healthHaver.healed - 1000f) < 0.001f);
    }

    private static void OwnSlotHealAppliesForItsOwnActivation()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 2, 6, 5f, 6f);
        plugin.TestDeliverExecutedAnswer(2, 447, 2, 6, 50f, 60f);
        Check("own-slot-heal-applies-once", plugin.TestHealApplied == 1);
        Check("own-slot-heal-clears-pending", plugin.TestPendingCount == 0);
    }

    private static void RejectedAnswerAlsoBelongsToItsOwner()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 3, 6, 5f, 6f);
        // A rejection for another peer's activation must not stop this peer's retransmission
        // either: only an answer that names this process may do that.
        plugin.TestDeliverRejectedAnswer(3, 447, 3, 6, 4);
        Check("other-slot-rejection-keeps-pending", plugin.TestPendingCount == 1);
        plugin.TestTickRequests(0.1f, 10.1f);
        Check("other-slot-rejection-keeps-retransmitting", plugin.TestSentRequests == 1);
        plugin.TestClearTransports();
        plugin.TestDeliverRejectedAnswer(2, 447, 3, 6, 4);
        Check("own-slot-rejection-clears-pending", plugin.TestPendingCount == 0);
        plugin.TestTickRequests(0.1f, 10.2f);
        Check("own-slot-rejection-stops-retransmitting", plugin.TestSentRequests == 0);
    }

    private static void EscapeProfilesKeepTheirOwnAnswerSemantics()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        // The escape's local half is a real teleport now: it needs a dungeon the destination room
        // belongs to, so the world is set up before the answer is delivered.
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        plugin.TestQueuePending(450, 4, 7, 5f, 6f);
        plugin.TestDeliverExecutedAnswer(3, 450, 4, 7, 100f, 200f);
        Check("other-slot-escape-answer-keeps-pending", plugin.TestPendingCount == 1);
        Check("other-slot-escape-answer-still-moves-nobody-locally",
            plugin.TestEscapeWorldHalves == 0 && plugin.TestTeleports == 0);
        plugin.TestDeliverExecutedAnswer(2, 450, 4, 7, 100f, 200f);
        Check("own-slot-escape-answer-clears-pending", plugin.TestPendingCount == 0);
        Check("own-slot-escape-answer-runs-the-world-half-once", plugin.TestEscapeWorldHalves == 1);
    }

    // ---------------------------------------------------------------------------------------------
    // Real-path controls: the real SendActiveItemRequest builds and sends the first packet, the real
    // TickActiveItemRequests retransmits it, the real answer handling retires it, and the real heal
    // path dedups it.  No hand-built packet, and the pending queue is the product's own list.
    // ---------------------------------------------------------------------------------------------
    private static void PrototypeReceiptsFollowTheSameMovement()
    {
        foreach (string scenario in new[] { "normal", "paused", "no-peer" })
        {
            EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
            AddTeleporter(); SetupEscapeFloor(100, 200);
            Time.unscaledTime = 0f;
            EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
            host.TestConfigureHost(2, "11580000-1111-1111-1111-111111111111");
            host.TestCoopPosition(2, 10f, 10f);
            client.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(450), 7, new Vector2(12f, 10f));
            host.TestHostRequest(client.TestLastRequestBytes);
            byte[] answer = host.TestAnswerAt(0);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.PauseMovement = scenario == "paused";
            client.TestReceiveWithoutAdvancing(answer);
            Check("prototype-receipt-not-on-result-" + scenario,
                client.TestSentReceipts == 0 && client.TestTeleports == 0 && client.TestPendingCount == 0);
            client.TestAdvanceCoroutines(.30f);
            client.TestReceiveWithoutAdvancing(answer);
            client.TestAdvanceCoroutines(.20f);
            Check("prototype-no-early-ack-on-replay-" + scenario,
                client.TestTeleports == 0 && client.TestSentReceipts == 0);
            EtgMultiplayer.EtgMultiplayerPlugin.TeleporterMovementApplied(new object());
            client.TestAdvanceCoroutines(.07f);
            Check("prototype-unrelated-movement-does-not-ack-" + scenario,
                client.TestTeleports == 0 && client.TestSentReceipts == 0);

            // The fixture applies the native position at 0.6 s. No presentation timer is required.
            if (scenario == "no-peer") client.TestDisconnect();
            client.TestAdvanceCoroutines(.07f);
            Check("prototype-ack-at-movement-" + scenario,
                client.TestTeleports == (player.PauseMovement ? 0 : 1)
                && client.TestSentReceipts == (scenario == "normal" ? 1 : 0));
            if (player.PauseMovement)
            {
                client.TestReceiveWithoutAdvancing(answer);
                client.TestAdvanceCoroutines(1f);
                Check("prototype-no-movement-no-ack-past-delay",
                    client.TestTeleports == 0 && client.TestSentReceipts == 0);
                player.PauseMovement = false;
            }
            if (scenario == "no-peer") client.TestConfigureClient(2);
            client.TestAdvanceCoroutines(.02f);
            Check("prototype-receipt-after-movement-and-peer-" + scenario,
                client.TestTeleports == 1 && client.TestSentReceipts == 1);
            byte[] receipt = client.TestSentReceiptPacket(0);
            byte[] original = receipt == null ? null : (byte[])receipt.Clone();
            host.TestHostRequest(receipt);
            Check("prototype-authority-confirms-movement-" + scenario,
                host.TestConfirmed == 1 && host.TestAcknowledgements == 1);
            client.TestReceiveWithoutAdvancing(answer);
            client.TestAdvanceCoroutines(.64f);
            byte[] replay = client.TestSentReceiptPacket(1);
            Check("prototype-repeated-result-replays-receipt-" + scenario,
                client.TestTeleports == 1 && client.TestSentReceipts == 2
                && client.TestReacks == 1 && SameBytes(original, replay));
            host.TestHostRequest(replay);
            Check("prototype-authority-settles-once-" + scenario,
                host.TestConfirmed == 1 && host.TestAcknowledgements == 1
                && host.TestExecutedCount == 1 && host.TestAckRejected == 0);
        }
    }

#if ACTIVE_ITEM_TELEFRAG
    private static void PrototypeTelefragAfterLanding()
    {
        foreach (string scenario in new[] { "single", "late-enemy", "synergy", "empty", "new-floor", "new-owner", "noncombat" })
        {
            var client = NewClient(2);
            AddTeleporter();
            SetupEscapeFloor(100, 200);
            RoomHandler target = GameManager.Instance.Dungeon.data.rooms[1];
            bool synergy = scenario == "synergy";
            if (synergy) target.area.IsProceduralRoom = true;
            else if (scenario != "noncombat")
                target.area.PrototypeRoomNormalSubcategory = PrototypeDungeonRoom.RoomNormalSubCategory.COMBAT;
            target.enemies = scenario == "late-enemy" ? 0 : 1;

            var host = new EtgMultiplayer.EtgMultiplayerPlugin();
            host.TestConfigureHost(2, "11580000-1111-1111-1111-111111111111");
            host.TestCoopPosition(2, 10f, 10f);
            client.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(450), 7, new Vector2(12f, 10f),
                true, (byte)(synergy ? 1 : 0));
            host.TestHostRequest(client.TestLastRequestBytes);
            client.TestReceiveWithoutAdvancing(host.TestAnswerAt(0));
            client.TestAdvanceCoroutines(.64f);
            byte[] receipt = client.TestSentReceiptPacket(0);
            host.TestHostRequest(receipt);
            Check("telefrag-ack-at-landing-" + scenario, host.TestConfirmed == 1 && client.TestTeleports == 1);

            // Native position write at 0.6 s, enemy selection at 1.5 s. Advance the host from arrival.
            host.TestAdvanceCoroutines(.5f);
            target.enemies = scenario == "empty" ? 0 : 1;
            if (scenario == "new-floor") host.TestClearAnswerRecord();
            if (scenario == "new-owner") host.TestRebindHostSlot("11580000-2222-2222-2222-222222222222");
            host.TestAdvanceCoroutines(.38f);
            Check("telefrag-not-early-" + scenario, target.singleTelefrags == 0 && target.roomTelefrags == 0);
            host.TestAdvanceCoroutines(.04f);
            int singles = scenario == "single" || scenario == "late-enemy" ? 1 : 0;
            Check("telefrag-at-deadline-" + scenario,
                target.singleTelefrags == singles && target.roomTelefrags == (synergy ? 1 : 0));
        }
    }
#endif

    private static void RealSendIsRetransmittedWhenTheRequestIsLost()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        uint ordinal = plugin.TestQueuePendingViaRealSend(447, 1, 6, 5f, 6f);
        Check("real-send-queues-the-request", ordinal == 1 && plugin.TestPendingCount == 1);
        Check("real-send-sends-one-request", plugin.TestSentRequests == 1);
        byte[] first = plugin.TestLastRequestBytes;
        Check("real-request-is-the-request-opcode-for-this-slot",
            first != null && first.Length == 28 && first[4] == 0x5B && first[5] == 2);
        Check("real-request-carries-the-item-and-ordinal",
            first != null && BitConverter.ToUInt32(first, 8) == 447 && BitConverter.ToUInt32(first, 12) == ordinal
            && first[24] == 6);
        // The wire drops it silently: only the real retransmission loop can save the spent item.
        plugin.TestTickRequests(0.2f, 10.2f);
        Check("lost-request-is-retransmitted-by-the-real-tick", plugin.TestSentRequests == 2);
        Check("retransmission-repeats-the-same-bytes", SameBytes(first, plugin.TestSentRequestPacket(1)));
        Check("retransmission-counts-an-attempt", plugin.TestPendingAttempts(0) == 2);
        plugin.TestDeliverExecutedAnswer(2, 447, ordinal, 6, 5f, 6f);
        Check("own-answer-clears-the-real-pending", plugin.TestPendingCount == 0);
        plugin.TestTickRequests(0.2f, 10.5f);
        Check("answered-request-is-not-sent-again", plugin.TestSentRequests == 2);
    }

    private static void ForeignAnswerThenTheRealTickStillRetransmits()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        uint ordinal = plugin.TestQueuePendingViaRealSend(447, 1, 6, 5f, 6f);
        byte[] first = plugin.TestLastRequestBytes;
        // Another peer's own first activation of the same item: same itemId, same ordinal, and the
        // answer is broadcast, so it reaches this client even though it is not this client's answer.
        plugin.TestDeliverExecutedAnswer(3, 447, ordinal, 6, 50f, 60f);
        Check("foreign-answer-keeps-the-real-pending", plugin.TestPendingCount == 1);
        Check("foreign-answer-keeps-the-real-request-identity",
            plugin.TestPendingItemId(0) == 447 && plugin.TestPendingOrdinal(0) == ordinal);
        Check("foreign-answer-does-not-count-as-an-attempt", plugin.TestPendingAttempts(0) == 1);
        plugin.TestTickRequests(0.2f, 10.2f);
        Check("real-tick-still-retransmits-after-a-foreign-answer", plugin.TestSentRequests == 2);
        Check("real-tick-retransmits-the-same-bytes-after-a-foreign-answer",
            SameBytes(first, plugin.TestSentRequestPacket(1)));
        plugin.TestDeliverExecutedAnswer(2, 447, ordinal, 6, 5f, 6f);
        Check("own-answer-clears-the-real-pending-once", plugin.TestPendingCount == 0);
        plugin.TestClearTransports();
        plugin.TestTickRequests(1f, 12f);
        Check("own-answer-ends-the-real-retransmission", plugin.TestSentRequests == 0);
    }

    private static void RepeatedAndGlobalHealAnswersAreNotWronglyLimited()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestDeliverExecutedAnswer(3, 447, 1, 6, 1f, 1f);
        Check("global-heal-applies-for-another-slot", plugin.TestHealApplied == 1 && plugin.TestSentReceipts == 1);
        plugin.TestDeliverExecutedAnswer(1, 447, 1, 6, 1f, 1f);
        Check("global-heal-applies-for-a-second-slot-with-the-same-ordinal",
            plugin.TestHealApplied == 2 && plugin.TestSentReceipts == 2);
        plugin.TestDeliverExecutedAnswer(1, 447, 1, 6, 1f, 1f);
        Check("repeated-answer-does-not-heal-again", plugin.TestHealApplied == 2 && plugin.TestHealAppliedKeys == 2
            && plugin.TestSentReceipts == 3 && plugin.TestReacks == 1
            && SameBytes(plugin.TestSentReceiptPacket(1), plugin.TestSentReceiptPacket(2)));
        plugin.TestDeliverExecutedAnswer(1, 447, 2, 6, 1f, 1f);
        Check("new-ordinal-heals-again", plugin.TestHealApplied == 3 && plugin.TestSentReceipts == 4);
        Check("global-heal-amount-is-the-items-own", Math.Abs(plugin.TestHealAmountLast - 1000f) < 0.001f);
        Check("global-heal-reaches-this-body",
            Math.Abs(GameManager.Instance.PrimaryPlayer.healthHaver.Health - 3000f) < 0.001f);
        for (uint ordinal = 10; ordinal <= 29; ordinal++)
            plugin.TestDeliverExecutedAnswer(3, 447, ordinal, 6, 1f, 1f);
        Check("many-distinct-activations-are-not-wrongly-limited",
            plugin.TestHealApplied == 23 && plugin.TestHealAppliedKeys == 23);
        var restoreOrdinal = plugin.GetType().GetMethod("RestoreActiveItemOrdinal", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (restoreOrdinal != null)
        {
            var recovered = NewClient(2);
            restoreOrdinal.Invoke(recovered, new object[] { 128u });
            recovered.TestDeliverExecutedAnswer(2, 447, 128u, 6, 1f, 1f);
            Check("cold-resume-ignores-old-own-slot-heal-and-ack", recovered.TestHealApplied == 0 && recovered.TestSentReceipts == 0);
            recovered.TestDeliverExecutedAnswer(3, 447, 128u, 6, 1f, 1f);
            Check("cold-resume-fence-does-not-hide-another-owners-heal", recovered.TestHealApplied == 1 && recovered.TestSentReceipts == 1);
            recovered.TestDeliverExecutedAnswer(2, 447, 129u, 6, 1f, 1f);
            recovered.TestDeliverExecutedAnswer(2, 447, 129u, 6, 1f, 1f);
            Check("cold-resume-new-own-result-can-heal-once-and-reack", recovered.TestHealApplied == 2 && recovered.TestSentReceipts == 3);

            var warm = NewClient(2);
            warm.TestDeliverExecutedAnswer(2, 447, 12u, 6, 1f, 1f);
            byte[] receipt = warm.TestSentReceiptPacket(0);
            restoreOrdinal.Invoke(warm, new object[] { 128u });
            warm.TestDeliverExecutedAnswer(2, 448, 12u, 6, 1f, 1f);
            Check("restored-cutoff-does-not-ack-a-different-item", warm.TestHealApplied == 1 && warm.TestSentReceipts == 1);
            warm.TestDeliverExecutedAnswer(2, 447, 12u, 6, 1f, 1f);
            Check("restored-cutoff-replays-known-receipt-without-healing", warm.TestHealApplied == 1
                && warm.TestSentReceipts == 2 && SameBytes(receipt, warm.TestSentReceiptPacket(1)));
        }
    }

    private static void OutOfRangeHealOwnersLeaveTheSameRequestPending()
    {
        var client = NewClient(2);
        HealthHaver body = GameManager.Instance.PrimaryPlayer.healthHaver;
        uint ordinal = client.TestQueuePendingViaRealSend(447, 1, 6, 1f, 1f);
        object pending = client.TestOnlyPendingIdentity;
        Check("invalid-heal-control-has-a-live-request", pending != null && client.TestPendingAttempts(0) == 1);
        foreach (int slot in new[] { 4, 5 })
        {
            long invalid = client.TestInvalid;
            client.TestDeliverExecutedAnswer(slot, 447, ordinal, 6, 1f, 1f);
            Check("invalid-heal-owner-rejected-" + slot, client.TestInvalid == invalid + 1);
            Check("invalid-heal-owner-no-effect-or-ack-" + slot,
                body.Health == 0f && body.healed == 0f && client.TestHealApplied == 0
                && client.TestHealAppliedKeys == 0 && client.TestSentReceipts == 0);
            Check("invalid-heal-owner-preserves-pending-" + slot,
                client.TestPendingCount == 1 && ReferenceEquals(client.TestOnlyPendingIdentity, pending)
                && client.TestPendingItemId(0) == 447 && client.TestPendingProfile(0) == 6
                && client.TestPendingOrdinal(0) == ordinal && client.TestPendingAttempts(0) == 1);
        }
        client.TestDeliverExecutedAnswer(2, 447, ordinal, 6, 1f, 1f);
        Check("valid-own-heal-still-settles-after-invalid-owners",
            client.TestInvalid == 2 && client.TestPendingCount == 0 && client.TestSentReceipts == 1
            && client.TestHealApplied == 1 && client.TestHealAppliedKeys == 1 && body.Health == 1000f);
        client.TestDeliverExecutedAnswer(0, 447, ordinal, 6, 1f, 1f);
        Check("host-slot-zero-can-share-heal",
            client.TestInvalid == 2 && client.TestSentReceipts == 2 && client.TestHealApplied == 2
            && client.TestHealAppliedKeys == 2 && body.Health == 2000f && client.TestSentReceiptPacket(1)[25] == 0);
    }

    private static void OrdinalReservationPreservesFirstSendAndRetryOrder()
    {
        var waiting = NewClient(2);
        if (waiting.GetType().GetMethod("RestoreActiveItemOrdinal", System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance) == null) return;
        PlayerItem item = (PlayerItem)PickupObjectDatabase.GetById(447);
        Time.unscaledTime = 0f;
        waiting.TestSetOrdinalReservation(true, 0u);
        for (int index = 0; index < 70; index++) waiting.TestSubmit(item, 6, new Vector2(1f, 1f));
        Check("ordinal-wait-is-logged-but-no-attempt-is-consumed", waiting.TestSentRequests == 0
            && waiting.TestPendingCount == 70 && waiting.TestPendingAttempts(0) == 0
            && waiting.TestHasLog("waiting for recovery or a durable ordinal reservation"));
        int checksBeforeTick = waiting.TestOrdinalReservationChecks;
        waiting.TestTickRequests(0.5f, 0.5f);
        Check("ordinal-wait-has-no-subsecond-poll", waiting.TestOrdinalReservationChecks == checksBeforeTick);
        waiting.TestTickRequests(7f, 7.5f);
        Check("ordinal-wait-polls-oldest-once-with-no-attempt", waiting.TestOrdinalReservationChecks == checksBeforeTick + 1
            && waiting.TestSentRequests == 0 && waiting.TestPendingAttempts(0) == 0);
        waiting.TestSetOrdinalReservation(true, 128u);
        waiting.TestSubmit(item, 6, new Vector2(1f, 1f));
        Check("ordinal-published-before-tick-cannot-leapfrog-waiters", waiting.TestSentRequests == 0);
        waiting.TestTickRequests(1f, 8.5f);
        // The runner drains nine quota ticks at each timestamp. Ordinal 65 would
        // retire the still-unanswered #1, so only #1..64 may consume attempts.
        bool ascending = waiting.TestSentRequests == 64 && waiting.TestPendingCount == 71;
        for (int index = 0; ascending && index < 64; index++)
            ascending = BitConverter.ToUInt32(waiting.TestSentRequestPacket(index), 12) == (uint)(index + 1)
                && waiting.TestPendingAttempts(index) == 1;
        for (int index = 64; ascending && index < 71; index++)
            ascending = waiting.TestPendingAttempts(index) == 0;
        Check("ordinal-first-sends-release-increasing-within-host-retirement-window", ascending);
        waiting.TestTickRequests(0.16f, 8.66f);
        bool descending = waiting.TestSentRequests == 128;
        for (int index = 0; descending && index < 64; index++)
            descending = SameBytes(waiting.TestSentRequestPacket(63 - index), waiting.TestSentRequestPacket(64 + index))
                && waiting.TestPendingAttempts(index) == 2;
        Check("ordinal-release-starts-normal-fast-budget-and-retries-in-reverse", descending);
        waiting.TestReceiveWithoutAdvancing(waiting.TestBuildAnswer(2, 447, 1, 6, new Vector2(1f, 1f), 0, 4));
        waiting.TestTickRequests(0f, 8.66f);
        Check("ordinal-settling-one-opens-only-65", waiting.TestSentRequests == 129
            && BitConverter.ToUInt32(waiting.TestSentRequestPacket(128), 12) == 65
            && waiting.TestHasPending(2) && waiting.TestPendingAttempts(64) == 0);

        var disabled = NewClient(2);
        disabled.TestSetOrdinalReservation(false, 0u);
        disabled.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(447), 6, new Vector2(1f, 1f));
        Check("disabled-recovery-sends-without-journal-or-reservation-lookup", disabled.TestSentRequests == 1
            && disabled.TestOrdinalReservationChecks == 0);
    }

    // ---------------------------------------------------------------------------------------------
    // C10: the authority's answer is the recorded outcome of the activation, not the request's point,
    // and the watermark is never evidence that an ordinal ran.
    // ---------------------------------------------------------------------------------------------
    private static void SetupEscapeFloor(int destinationX, int destinationY)
    {
        GameManager.Instance = new GameManager();
        GameManager.Instance.PrimaryPlayer = new PlayerController();
        DungeonData data = GameManager.Instance.Dungeon.data;
        data.rooms.Clear();
        RoomHandler start = new RoomHandler();
        start.area.basePosition = new IntVector2(10, 10);
        // Only the far room is eligible, so the authority's own pick is deterministic and provably not
        // the room the initiator is standing in (and not the point the request carried).
        start.IsStandardRoom = false;
        start.EverHadEnemies = false;
        RoomHandler far = new RoomHandler();
        far.area.basePosition = new IntVector2(destinationX, destinationY);
        data.rooms.Add(start);
        data.rooms.Add(far);
    }

    private static void AddTeleporter()
    {
        TeleporterPrototypeItem tele = new TeleporterPrototypeItem();
        tele.PickupObjectId = 450;
        PickupObjectDatabase.Items[450] = tele;
    }

    private static bool AnswerExistsFor(EtgMultiplayer.EtgMultiplayerPlugin host, uint ordinal)
    {
        for (int i = 0; ; i++)
        {
            byte[] answer = host.TestAnswerAt(i);
            if (answer == null) return false;
            if (BitConverter.ToUInt32(answer, 12) == ordinal && answer[5] == 1) return true;
        }
    }

    private static byte[] WithOrdinal(byte[] template, uint ordinal)
    {
        byte[] copy = (byte[])template.Clone();
        BitConverter.GetBytes(ordinal).CopyTo(copy, 12);
        return copy;
    }

    private static void AuthorityAnswersCarryTheAppliedResultAndReplayVerbatim()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "11111111-1111-1111-1111-111111111111");
        host.TestCoopPosition(2, 10f, 10f);
        uint ordinal = client.TestQueuePendingViaRealSend(450, 1, 7, 12f, 10f);
        Check("c10-client-sends-the-real-request-packet", ordinal == 1 && client.TestSentRequests == 1);
        byte[] request = client.TestLastRequestBytes;
        Check("c10-host-accepts-the-wire-request-with-one-answer", host.TestHostRequest(request) == 1);
        byte[] first = host.TestAnswerAt(0);
        Check("c10-answer-is-the-executed-result-for-this-slot",
            first != null && first[4] == 0x5E && first[5] == 1 && first[25] == 2
            && BitConverter.ToUInt32(first, 12) == ordinal && first[24] == 7);
        Check("c10-answer-carries-the-authoritys-own-destination",
            first != null && Math.Abs(BitConverter.ToSingle(first, 16) - 100f) < 0.001f
            && Math.Abs(BitConverter.ToSingle(first, 20) - 200f) < 0.001f);
        Check("c10-answer-is-not-the-requests-point",
            first != null && Math.Abs(BitConverter.ToSingle(first, 16) - 12f) > 0.5f);
        client.TestTickRequests(0.2f, 10.2f);
        byte[] retransmit = client.TestSentRequestPacket(1);
        Check("c10-retransmission-repeats-the-request-bytes", SameBytes(request, retransmit));
        Check("c10-host-replays-the-recorded-answer",
            host.TestHostRequest(retransmit) == 1 && host.TestReplays == 1);
        Check("c10-replayed-answer-is-byte-identical", SameBytes(first, host.TestAnswerAt(1)));
        Check("c10-retransmission-does-not-run-the-effect-again",
            host.TestExecutedCount == 1 && host.TestEscAcceptedCount == 1);
        byte[] replay = host.TestAnswerAt(1);
        if (replay != null) client.TestReceive(replay);
        Check("c10-client-applies-the-answer-once", client.TestPendingCount == 0
            && client.TestEscapeWorldHalves == 1);
        Check("c10-client-destination-is-the-applied-point-not-the-request",
            Math.Abs(client.TestEscapeDestinationX - 100f) < 0.001f
            && Math.Abs(client.TestEscapeDestinationY - 200f) < 0.001f);
        Time.unscaledTime = 0.5f;
        GameManager.Instance.Dungeon.data.rooms[1].area.basePosition = new IntVector2(300, 400);
        uint second = client.TestQueuePendingViaRealSend(450, 2, 7, 12f, 10f);
        byte[] request2 = client.TestLastRequestBytes;
        Check("c10-second-activation-is-answered", second == 2 && host.TestHostRequest(request2) == 1);
        byte[] answer2 = host.TestAnswerAt(2);
        Check("c10-second-answer-carries-its-own-destination",
            answer2 != null && Math.Abs(BitConverter.ToSingle(answer2, 16) - 300f) < 0.001f
            && Math.Abs(BitConverter.ToSingle(answer2, 20) - 400f) < 0.001f);
        if (answer2 != null) client.TestReceive(answer2);
        Check("c10-two-consecutive-activations-both-complete",
            client.TestPendingCount == 0 && client.TestEscapeWorldHalves == 2
            && Math.Abs(client.TestEscapeDestinationX - 300f) < 0.001f && host.TestExecutedCount == 2);
    }

    private static void UnrecordedAndFailedOutcomesAreNeverAnnouncedAsExecuted()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "22222222-2222-2222-2222-222222222222");
        host.TestCoopPosition(2, 10f, 10f);
        client.TestQueuePendingViaRealSend(450, 1, 7, 12f, 10f);
        byte[] first = client.TestLastRequestBytes;
        host.TestHostRequest(first);
        byte[] recorded = host.TestAnswerAt(0);
        Time.unscaledTime = 0.5f;
        client.TestQueuePendingViaRealSend(450, 66, 7, 12f, 10f);
        byte[] beyondWindow = client.TestLastRequestBytes;
        host.TestHostRequest(beyondWindow);
        int answersBefore = host.TestBroadcastAnswers;
        // #914 changes the old 1 -> 3 -> 2 policy to 1 -> 66 -> 2: age 64 is outside the window.
        // The original four checks remain; a nearby unseen ordinal is covered separately below.
        Check("c10-unrecorded-old-ordinal-produces-no-answer",
            host.TestHostRequest(WithOrdinal(first, 2u)) == 0 && host.TestBroadcastAnswers == answersBefore);
        Check("c10-unrecorded-old-ordinal-is-counted-as-unproven", host.TestUnprovenReplay == 1);
        Check("c10-unrecorded-old-ordinal-is-not-executed", host.TestExecutedCount == 2);
        Check("c10-no-executed-answer-ever-names-the-unrecorded-ordinal", !AnswerExistsFor(host, 2u));
        // The same ordinal rewritten with another item is a contradiction, not a retransmission: the
        // authority never hands it the result of an activation it never asked for, and the recorded bytes
        // stay exactly what they were.
        byte[] rewritten = (byte[])first.Clone();
        BitConverter.GetBytes(451).CopyTo(rewritten, 8);
        Check("c10-rewritten-ordinal-is-answered-with-nothing-it-could-claim",
            host.TestHostRequest(rewritten) == 1 && host.TestAnswerAt(host.TestBroadcastAnswers - 1)[5] == 0
            && host.TestAnswerAt(host.TestBroadcastAnswers - 1)[6] == 6);
        Check("c10-rewritten-ordinal-is-counted-as-a-conflict", host.TestConflicts == 1);
        host.TestHostRequest(first);
        Check("c10-the-recorded-bytes-still-replay-unchanged",
            SameBytes(recorded, host.TestAnswerAt(host.TestBroadcastAnswers - 1)));
        // The effect itself throws after doing part of its work: nothing may be announced as executed,
        // and the part that really happened stays a recorded fact.
        Time.unscaledTime = 1.0f;
        client.TestQueuePendingViaRealSend(450, 67, 7, 12f, 10f);
        byte[] fourth = client.TestLastRequestBytes;
        host.TestFailNextExecution();
        answersBefore = host.TestBroadcastAnswers;
        Check("c10-failed-execution-is-answered-as-terminal-indeterminate",
            host.TestHostRequest(fourth) == 1 && host.TestBroadcastAnswers == answersBefore + 1
            && host.TestAnswerAt(answersBefore)[5] == 0 && host.TestAnswerAt(answersBefore)[6] == 7);
        Check("c10-failed-execution-is-recorded-as-unknown", host.TestUnknown == 1);
        Check("c10-failed-execution-keeps-the-partial-work-fact",
            host.TestEscAcceptedCount == 3 && Math.Abs(host.TestEscapeAuthorityX - 100f) < 0.001f);
        client.TestTickRequests(0.2f, 11.2f);
        // The client still has earlier pendings (1 and 66) it never saw answered, so the tick retransmits
        // several requests: take the one that really carries the unknown ordinal.
        byte[] fourthAgain = null;
        for (int i = 0; i < client.TestSentRequests; i++)
        {
            byte[] candidate = client.TestSentRequestPacket(i);
            if (candidate != null && BitConverter.ToUInt32(candidate, 12) == 67u) fourthAgain = candidate;
        }
        Check("c10-unknown-ordinal-is-retransmitted", fourthAgain != null);
        Check("c10-unknown-ordinal-retransmit-is-answered-indeterminate",
            host.TestHostRequest(fourthAgain) == 1
            && host.TestAnswerAt(host.TestBroadcastAnswers - 1)[6] == 7);
        Check("c10-unknown-ordinal-is-not-executed-again",
            host.TestEscAcceptedCount == 3 && host.TestExecutedCount == 2);
    }

    private static void TheAnswerRecordIsBoundedAndBoundToTheConnection()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "33333333-3333-3333-3333-333333333333");
        host.TestCoopPosition(2, 10f, 10f);
        for (int i = 0; i < 40; i++)
        {
            Time.unscaledTime = i * 0.5f;
            client.TestQueuePendingViaRealSend(450, (uint)(1 + i), 7, 12f, 10f);
            host.TestHostRequest(client.TestLastRequestBytes);
        }
        // Nobody confirmed a single result, so only the thirty-two that fit were executed: the overflow is
        // deferred (no effect ran, no record was dropped), never silently forgotten.
        Check("c10-thirty-two-activations-are-executed-without-any-confirmation",
            host.TestExecutedCount == 32 && host.TestEscAcceptedCount == 32);
        Check("c10-answer-record-is-bounded", host.TestAnswerCacheSize == 32);
        Check("c10-no-unconfirmed-result-was-ever-dropped", host.TestAnswerEvicted == 0);
        Check("c10-the-overflow-is-deferred-not-lost", host.TestDeferred == 8);
        Check("c10-pressure-re-sends-unconfirmed-results", host.TestResends >= 1);
        bool deferredAnnouncedAsExecuted = false;
        for (int i = 0; i < host.TestBroadcastAnswers; i++)
        {
            byte[] answer = host.TestAnswerAt(i);
            if (answer[5] == 1 && BitConverter.ToUInt32(answer, 12) > 32u) deferredAnnouncedAsExecuted = true;
        }
        Check("c10-no-deferred-ordinal-is-ever-announced-as-executed", !deferredAnnouncedAsExecuted);
        // The initiator confirms one result; that frees exactly that slot and admits the next activation.
        byte[] ownAnswer = null;
        for (int i = 0; i < host.TestBroadcastAnswers; i++)
        {
            byte[] answer = host.TestAnswerAt(i);
            if (answer[5] == 1 && BitConverter.ToUInt32(answer, 12) == 1u) ownAnswer = answer;
        }
        if (ownAnswer != null) client.TestReceive(ownAnswer);
        byte[] receipt = client.TestSentReceiptPacket(0);
        Check("c10-the-initiator-confirms-the-result-it-received",
            receipt != null && (receipt[26] & 0x80) != 0 && BitConverter.ToUInt32(receipt, 12) == 1u);
        int beforeReceipt = host.TestBroadcastAnswers;
        Check("c10-a-receipt-confirms-instead-of-executing",
            receipt != null && host.TestHostRequest(receipt) == 0
            && host.TestBroadcastAnswers == beforeReceipt && host.TestConfirmed == 1);
        Time.unscaledTime = 100f;
        client.TestQueuePendingViaRealSend(450, 41, 7, 12f, 10f);
        Check("c10-a-confirmed-result-frees-space-for-the-next-activation",
            host.TestHostRequest(client.TestLastRequestBytes) == 1 && host.TestExecutedCount == 33
            && host.TestAnswerEvicted == 1);
        host.TestRebindHostSlot("44444444-4444-4444-4444-444444444444");
        Time.unscaledTime = 101f;
        client.TestQueuePendingViaRealSend(450, 1, 7, 12f, 10f);
        Check("c10-rebound-connection-treats-its-ordinal-as-new",
            host.TestHostRequest(client.TestLastRequestBytes) == 1 && host.TestSlotRebinds == 1
            && host.TestExecutedCount == 34);
        host.TestClearAnswerRecord();
        Check("c10-session-change-clears-the-record", host.TestAnswerCacheSize == 0);
        client.TestQueuePendingViaRealSend(450, 42, 7, 12f, 10f);
        Check("c10-after-a-session-change-the-same-shape-request-is-new",
            host.TestHostRequest(client.TestLastRequestBytes) == 1 && host.TestReplays == 0);
    }

    // The result contract (R11): a result slot is reserved before anything is resolved or executed; a full
    // record defers the activation instead of executing an effect whose result it could not stand behind;
    // unconfirmed results are never dropped (the authority slow-resends them so their initiator can
    // confirm and free the space); an effect that threw is answered as a terminal indeterminate instead of
    // silence; a contradicting duplicate is never answered with the recorded result; and a slot that
    // changes connection does not inherit the previous connection's watermark.
    private static void ResultsAreAdmittedConfirmedAndNeverLost()
    {
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "22222222-2222-2222-2222-222222222222");
        host.TestCoopPosition(2, 10f, 10f);
        // The client's own setup resets this process's item database and world, so the item and the floor
        // come after it - the same order the earlier suites use.
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;

        // Thirty-two accepted activations whose results nobody confirms: the answers are only sent out, no
        // receipt comes back for them.
        for (uint ordinal = 1; ordinal <= 32u; ordinal++)
        {
            Time.unscaledTime = ordinal * 0.5f;
            client.TestQueuePendingViaRealSend(450, ordinal, 7, 12f, 10f);
            int accepted = host.TestHostRequest(client.TestLastRequestBytes);
            if (ordinal == 1) Check("r11-activations-are-accepted-with-one-answer-each", accepted == 1);
        }
        Check("r11-thirty-two-results-are-recorded", host.TestAnswerCacheSize == 32);
        Check("r11-no-unconfirmed-result-was-ever-dropped",
            host.TestAnswerEvicted == 0 && host.TestConfirmed == 0);

        // The thirty-third activation finds the record full of results nobody confirmed.
        client.TestQueuePendingViaRealSend(450, 33u, 7, 12f, 10f);
        byte[] request33 = client.TestLastRequestBytes;
        int broadcastsBefore = host.TestBroadcastAnswers;
        host.TestHostRequest(request33);
        byte[] deferredAnswer = null;
        byte[] reSentAnswer = null;
        for (int i = broadcastsBefore; i < host.TestBroadcastAnswers; i++)
        {
            byte[] answer = host.TestAnswerAt(i);
            if (answer[5] == 0 && answer[6] == 6) deferredAnswer = answer;
            if (answer[5] == 1) reSentAnswer = answer;
        }
        Check("r11-a-full-record-defers-instead-of-executing",
            host.TestDeferred == 1 && host.TestExecutedCount == 32 && host.TestEscAcceptedCount == 32);
        Check("r11-the-deferred-answer-claims-nothing",
            deferredAnswer != null && BitConverter.ToUInt32(deferredAnswer, 12) == 33u);
        Check("r11-pressure-re-sends-unconfirmed-results",
            reSentAnswer != null && host.TestResends == 32);
        int resendsAfterFirstPressure = (int)host.TestResends;
        host.TestHostRequest(request33);
        Check("r11-the-re-send-cadence-is-a-state-machine-not-a-fast-retry",
            host.TestResends == resendsAfterFirstPressure);
        Check("r11-nothing-was-reclaimed-to-make-room", host.TestAnswerEvicted == 0);

        // The initiator receives one of those re-sent results (its own first activation) and confirms it.
        byte[] ownAnswer = null;
        for (int i = broadcastsBefore; i < host.TestBroadcastAnswers; i++)
        {
            byte[] answer = host.TestAnswerAt(i);
            if (answer[5] == 1 && answer[25] == 2 && BitConverter.ToUInt32(answer, 12) == 1u) ownAnswer = answer;
        }
        Check("r11-the-re-sent-result-reaches-its-initiator", ownAnswer != null);
        long pendingsBefore = client.TestPendingCount;
        Diag("r11-receipt pendingsBefore=" + pendingsBefore + " receipts=" + client.TestSentReceipts
            + " confirmationsSent=" + client.TestConfirmationsSent
            + " ownAnswer=" + (ownAnswer == null ? "null" : (ownAnswer[5] + "/" + ownAnswer[25] + "/"
                + BitConverter.ToUInt32(ownAnswer, 12))));
        if (ownAnswer != null) client.TestReceive(ownAnswer);
        Diag("r11-receipt after pendings=" + client.TestPendingCount + " receipts=" + client.TestSentReceipts
            + " confirmationsSent=" + client.TestConfirmationsSent
            + " worldHalves=" + client.TestEscapeWorldHalves + " reacks=" + client.TestReacks);
        Check("r11-receiving-a-result-sends-a-receipt",
            client.TestPendingCount == pendingsBefore - 1 && client.TestConfirmationsSent == 1);
        byte[] receipt = client.TestSentReceiptPacket(0);
        byte[] firstRequest = client.TestSentRequestPacket(0);
        Check("r11-the-receipt-reuses-the-request-with-the-receipt-flag",
            receipt != null && firstRequest != null && (receipt[26] & 0x80) != 0
            && BitConverter.ToUInt32(receipt, 12) == 1u && receipt[8] == firstRequest[8]
            && receipt[24] == firstRequest[24]);
        int broadcastsBeforeReceipt = host.TestBroadcastAnswers;
        Check("r11-a-receipt-confirms-instead-of-executing",
            receipt != null && host.TestHostRequest(receipt) == 0
            && host.TestBroadcastAnswers == broadcastsBeforeReceipt
            && host.TestExecutedCount == 32 && host.TestConfirmed == 1);
        Check("r11-the-confirmed-result-stays-until-space-is-needed", host.TestAnswerCacheSize == 32);
        Time.unscaledTime = 40f;
        Check("r11-the-deferred-activation-is-admitted-once-space-exists",
            host.TestHostRequest(request33) == 1 && host.TestExecutedCount == 33
            && host.TestEscAcceptedCount == 33 && host.TestAnswerEvicted == 1);

        // The terminal and conflict/rebind half runs on a fresh authority: the record above is deliberately
        // full of unconfirmed results, which is the state that was under test.
        EtgMultiplayer.EtgMultiplayerPlugin host2 = new EtgMultiplayer.EtgMultiplayerPlugin();
        host2.TestConfigureHost(2, "55555555-5555-5555-5555-555555555555");
        host2.TestCoopPosition(2, 10f, 10f);
        EtgMultiplayer.EtgMultiplayerPlugin client2 = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin other2 = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 50f;
        client2.TestQueuePendingViaRealSend(450, 1u, 7, 12f, 10f);
        byte[] first2 = client2.TestLastRequestBytes;
        Check("r11-the-fresh-authority-accepts-its-first-activation",
            host2.TestHostRequest(first2) == 1 && host2.TestExecutedCount == 1);

        // The same ordinal with a different activation is a contradiction: it is never answered with the
        // recorded result, and the initiator's legal request still converges on that record.
        byte[] conflict = (byte[])first2.Clone();
        BitConverter.GetBytes(99f).CopyTo(conflict, 16);
        long conflictsBefore = host2.TestConflicts;
        int beforeConflict = host2.TestBroadcastAnswers;
        host2.TestHostRequest(conflict);
        Check("r11-a-contradicting-duplicate-is-never-answered-with-the-recorded-result",
            host2.TestConflicts == conflictsBefore + 1 && host2.TestAnswerAt(beforeConflict)[5] == 0
            && host2.TestAnswerAt(beforeConflict)[6] == 6);
        long replaysBeforeOriginal = host2.TestReplays;
        host2.TestHostRequest(first2);
        Check("r11-the-original-request-still-converges-on-its-recorded-result",
            host2.TestReplays == replaysBeforeOriginal + 1 && host2.TestExecutedCount == 1);

        // An effect that threw after part of its work is a terminal statement, not silence.
        Time.unscaledTime = 51f;
        client2.TestQueuePendingViaRealSend(450, 2u, 7, 12f, 10f);
        byte[] request2 = client2.TestLastRequestBytes;
        host2.TestFailNextExecution();
        int beforeIndeterminate = host2.TestBroadcastAnswers;
        host2.TestHostRequest(request2);
        byte[] indeterminate = host2.TestAnswerAt(beforeIndeterminate);
        Check("r11-an-effect-that-threw-is-answered-as-a-terminal-indeterminate",
            indeterminate != null && indeterminate[5] == 0 && indeterminate[6] == 7
            && host2.TestIndeterminate == 1 && host2.TestExecutedCount == 1);
        long replaysBefore = host2.TestReplays;
        host2.TestHostRequest(request2);
        Check("r11-an-indeterminate-result-is-never-replayed-as-executed",
            host2.TestReplays == replaysBefore && host2.TestExecutedCount == 1
            && host2.TestAnswerAt(host2.TestBroadcastAnswers - 1)[6] == 7);
        long pendingsBeforeAnswer = client2.TestPendingCount;
        if (indeterminate != null) client2.TestReceive(indeterminate);
        Check("r11-the-client-ends-an-indeterminate-request-without-applying",
            client2.TestPendingCount == pendingsBeforeAnswer - 1
            && client2.TestIndeterminateAnswers == 1);

        // The slot changes hands: the new connection's ordinal one is a new activation, not the previous
        // owner's retransmission - the previous owner's watermark must not survive the rebind.
        host2.TestRebindHostSlot("44444444-4444-4444-4444-444444444444");
        Time.unscaledTime = 52f;
        other2.TestQueuePendingViaRealSend(450, 1u, 7, 12f, 10f);
        int rebindBefore = host2.TestBroadcastAnswers;
        host2.TestHostRequest(other2.TestLastRequestBytes);
        byte[] reboundAnswer = host2.TestAnswerAt(rebindBefore);
        Check("r11-a-rebound-slot-executes-its-new-ordinal-one",
            host2.TestExecutedCount == 2 && reboundAnswer != null && reboundAnswer[5] == 1
            && host2.TestSlotRebinds == 1);
    }

    // #745: ordinary rejections are terminal receipts, not applied effects or unknown outcomes.
    // Drive real finite-range preflight, delivery, client bookkeeping and host settlement for every
    // ordinal; a shared profile's rejected activation must have only its owner as a consumer.
    private static void OrdinaryRejectionsReleaseCapacityForTheNextLegalUse()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin other = new EtgMultiplayer.EtgMultiplayerPlugin();
        other.TestConfigureClient(3);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "74500001-1111-1111-1111-111111111111");
        host.TestAddConsumerPeer(8, 3, "74500002-2222-2222-2222-222222222222");
        host.TestCoopPosition(2, 10f, 10f);
        int instantiationsBefore = UnityEngine.Object.instantiations;
        bool allRejected = true, allReceipted = true, allSettled = true, allOwnerOnly = true;
        for (uint ordinal = 1; ordinal <= 32; ordinal++)
        {
            Time.unscaledTime = ordinal;
            client.TestQueuePendingViaRealSend(449, ordinal, 1, 100f, 10f, 3);
            int firstAnswer = host.TestBroadcastAnswers;
            int sent = host.TestHostRequest(client.TestLastRequestBytes);
            byte[] answer = host.TestAnswerAt(firstAnswer);
            allRejected &= sent == 1 && answer != null && answer[5] == 0 && answer[6] == 2
                && answer[26] == 3 && BitConverter.ToUInt32(answer, 12) == ordinal;
            if (answer != null) client.TestReceive(answer);
            byte[] receipt = client.TestSentReceiptPacket((int)ordinal - 1);
            allReceipted &= receipt != null && receipt[6] == 3 && receipt[25] == 2
                && receipt[26] == 0x83 && BitConverter.ToUInt32(receipt, 12) == ordinal
                && client.TestPendingCount == 0;
            host.TestHostRequest(receipt);
            allSettled &= host.TestConfirmed == ordinal && host.TestAcknowledgements == ordinal;
            allOwnerOnly &= host.TestAnswerConsumers((int)ordinal - 1) == 1;
        }
        Check("i745-thirty-two-range-rejections-keep-their-reason-and-flags", allRejected);
        Check("i745-every-rejection-sends-an-explicit-kind-three-receipt", allReceipted);
        Check("i745-all-thirty-two-rejections-settle-on-the-host", allSettled
            && host.TestAnswerCacheSize == 32 && host.TestAckRejected == 0);
        Check("i745-shared-profile-rejections-only-wait-for-the-owner", allOwnerOnly
            && host.TestBroadcastAnswers == 32);
        Check("i745-rejections-never-apply-or-become-unknown", host.TestExecutedCount == 0
            && host.TestUnknown == 0 && client.TestIndeterminateAnswers == 0
            && client.TestPresentationPlayed == 0 && UnityEngine.Object.instantiations == instantiationsBefore);

        Time.unscaledTime = 40f;
        client.TestQueuePendingViaRealSend(449, 33, 1, 12f, 10f);
        int beforeLegal = host.TestBroadcastAnswers;
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] legal = host.TestAnswerAt(beforeLegal);
        Check("i745-the-thirty-third-legal-use-executes-after-rejection-receipts",
            legal != null && legal[5] == 1 && BitConverter.ToUInt32(legal, 12) == 33
            && host.TestExecutedCount == 1 && host.TestAnswerEvicted == 1
            && host.TestAnswerCacheSize == 32 && host.TestDeferred == 0);
        if (legal != null) { client.TestReceive(legal); other.TestReceive(legal); }
        host.TestHostRequest(client.TestSentReceiptPacket(32));
        Check("i745-legal-shared-results-still-wait-for-the-other-consumer", host.TestConfirmed == 32);
        host.TestHostRequestFrom(8, other.TestSentReceiptPacket(0));
        Check("i745-the-legal-shared-result-retains-its-existing-contract",
            host.TestConfirmed == 33 && client.TestPendingCount == 0
            && client.TestPresentationPlayed == 1 && other.TestPresentationPlayed == 1);
    }

    private static void ReclaimedRejectionsRemainTerminalWhenTheOwnerMovesIntoRange()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "74500005-5555-5555-5555-555555555555");
        host.TestCoopPosition(2, 10f, 10f);
        Time.unscaledTime = 0f;
        client.TestQueuePendingViaRealSend(449, 1, 1, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] first = host.TestAnswerAt(0);
        if (first != null) client.TestReceive(first);
        host.TestHostRequest(client.TestSentReceiptPacket(0));
        Check("i745-reclaim-scenario-starts-with-only-ordinal-one-executed",
            first != null && first[5] == 1 && host.TestExecutedCount == 1 && host.TestConfirmed == 1);

        byte[] delayedRequest = null;
        bool everyRejectionSettled = true;
        for (uint ordinal = 2; ordinal <= 34; ordinal++)
        {
            Time.unscaledTime = ordinal;
            client.TestQueuePendingViaRealSend(449, ordinal, 1, 100f, 10f, 3);
            if (ordinal == 2) delayedRequest = client.TestLastRequestBytes;
            int answerIndex = host.TestBroadcastAnswers;
            host.TestHostRequest(client.TestLastRequestBytes);
            byte[] rejected = host.TestAnswerAt(answerIndex);
            if (rejected != null) client.TestReceive(rejected);
            byte[] receipt = client.TestSentReceiptPacket((int)ordinal - 1);
            host.TestHostRequest(receipt);
            everyRejectionSettled &= rejected != null && rejected[5] == 0 && rejected[6] == 2
                && BitConverter.ToUInt32(rejected, 12) == ordinal
                && receipt != null && receipt[6] == 3 && host.TestConfirmed == ordinal;
        }
        Check("i745-only-rejections-follow-success-and-reclaim-the-old-rejection",
            everyRejectionSettled && host.TestExecutedCount == 1 && host.TestAnswerEvicted == 2
            && host.TestAnswerCacheSize == 32 && host.TestDeferred == 0 && host.TestAckRejected == 0);

        // No newer success may advance the watermark for this assertion. Move the owner instead:
        // the old request's identical point is now legal, but its terminal rejection must survive eviction.
        host.TestCoopPosition(2, 100f, 10f);
        Time.unscaledTime = 40f;
        int answersBefore = host.TestBroadcastAnswers;
        int explosionsBefore = UnityEngine.Exploder.explosions;
        int sent = host.TestHostRequest(delayedRequest);
        Check("i745-an-evicted-rejection-is-not-executed-when-its-old-request-arrives-in-range",
            delayedRequest != null && sent == 0 && host.TestBroadcastAnswers == answersBefore
            && host.TestUnprovenReplay == 1 && host.TestExecutedCount == 1
            && UnityEngine.Exploder.explosions == explosionsBefore && host.TestConfirmed == 34);
    }

    private static void LostAndLateRejectionReceiptsConvergeWithoutEffects()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "74500003-3333-3333-3333-333333333333");
        host.TestCoopPosition(2, 10f, 10f);
        // The installed folding table supports neither strike nor heal: both requests reach profile rejection.
        client.TestQueuePendingViaRealSend(451, 1, 1, 12f, 10f, 3);
        byte[] request = client.TestLastRequestBytes;
        host.TestHostRequest(request);
        byte[] rejection = host.TestAnswerAt(0);
        if (rejection != null) client.TestReceive(rejection);
        byte[] receipt = client.TestSentReceiptPacket(0);
        Check("i745-profile-rejection-is-terminal-but-not-unknown", rejection != null
            && rejection[5] == 0 && rejection[6] == 5 && client.TestPendingCount == 0
            && receipt != null && receipt[6] == 3 && host.TestConfirmed == 0);
        // Lose the receipt, not the answer. The authority's real tick must replay the rejection.
        Time.unscaledTime = 20f;
        host.TestHostTick();
        byte[] replay = host.TestAnswerAt(1);
        if (replay != null) client.TestReceive(replay);
        byte[] repeated = client.TestSentReceiptPacket(1);
        Check("i745-a-lost-rejection-receipt-is-repeated-from-the-client-ring",
            SameBytes(rejection, replay) && SameBytes(receipt, repeated)
            && client.TestReacks == 1 && client.TestSentReceipts == 2);
        host.TestHostRequest(repeated);
        host.TestHostRequest(repeated);
        int answersBeforeSettledTick = host.TestBroadcastAnswers;
        Time.unscaledTime = 22f;
        host.TestHostTick();
        Check("i745-replayed-rejection-settles-once-and-stops-host-resends", host.TestConfirmed == 1
            && host.TestAcknowledgements == 1 && host.TestBroadcastAnswers == answersBeforeSettledTick
            && host.TestExecutedCount == 0 && host.TestUnknown == 0 && client.TestPresentationPlayed == 0);

        // This receiving process has no pending or cached ACK for the late first answer. The request
        // was generated normally by the sender; only the delivery is delayed to the empty client.
        EtgMultiplayer.EtgMultiplayerPlugin late = new EtgMultiplayer.EtgMultiplayerPlugin();
        late.TestConfigureClient(2);
        client.TestQueuePendingViaRealSend(451, 2, 6, 12f, 10f, 3);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] lateAnswer = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        if (lateAnswer != null) late.TestReceive(lateAnswer);
        byte[] lateReceipt = late.TestSentReceiptPacket(0);
        Check("i745-a-late-rejection-preserves-nonzero-request-flags", lateReceipt != null
            && lateReceipt[6] == 3 && lateReceipt[26] == 0x83 && late.TestPendingCount == 0);
        host.TestHostRequest(lateReceipt);
        Check("i745-a-late-rejection-settles-without-pending-or-shared-effects",
            host.TestConfirmed == 2 && host.TestAckRejected == 0
            && late.TestHealApplied == 0 && late.TestIndeterminateAnswers == 0);
        if (lateAnswer != null) late.TestReceive(lateAnswer);
        Check("i745-a-late-rejection-can-also-repeat-its-receipt",
            late.TestReacks == 1 && SameBytes(lateReceipt, late.TestSentReceiptPacket(1)));
    }

    private static void BusyRejectionsAndDeferredAnswersKeepDistinctReceiptSemantics()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "74500004-4444-4444-4444-444444444444");
        host.TestCoopPosition(2, 10f, 10f);
        Time.unscaledTime = 0f;
        client.TestQueuePendingViaRealSend(447, 1, 6, 10f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] executed = host.TestAnswerAt(0);
        client.TestQueuePendingViaRealSend(447, 2, 6, 10f, 10f, 1);
        byte[] busyRequest = client.TestLastRequestBytes;
        host.TestHostRequest(busyRequest);
        byte[] busy = host.TestAnswerAt(1);
        if (busy != null) client.TestReceive(busy);
        byte[] receipt = client.TestSentReceiptPacket(0);
        Check("i745-busy-is-a-definite-rejection-with-kind-three", busy != null
            && busy[5] == 0 && busy[6] == 4 && receipt != null && receipt[6] == 3
            && receipt[26] == 0x81 && client.TestHealApplied == 0);
        if (receipt != null)
        {
            byte[] wrongKind = (byte[])receipt.Clone();
            wrongKind[6] = 1;
            host.TestHostRequest(wrongKind);
            wrongKind[6] = 2;
            host.TestHostRequest(wrongKind);
        }
        Check("i745-rejections-cannot-be-confirmed-as-executed-or-unknown",
            host.TestAckRejected == 2 && host.TestConfirmed == 0);
        host.TestHostRequest(receipt);
        Check("i745-busy-rejection-settles-without-reexecuting", host.TestConfirmed == 1
            && host.TestExecutedCount == 1 && host.TestUnknown == 0);

        // A conflicting replay produces a real Deferred answer for the cached rejection's ordinal.
        // Even with a kind-3 receipt in the ring, no receipt may be repeated for Deferred.
        byte[] conflict = (byte[])busyRequest.Clone();
        BitConverter.GetBytes(11f).CopyTo(conflict, 16);
        host.TestHostRequest(conflict);
        byte[] deferred = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        long receiptsBefore = client.TestSentReceipts;
        long reacksBefore = client.TestReacks;
        if (deferred != null) client.TestReceive(deferred);
        Check("i745-deferred-never-replays-a-cached-rejection-receipt", deferred != null
            && deferred[5] == 0 && deferred[6] == 6
            && client.TestSentReceipts == receiptsBefore && client.TestReacks == reacksBefore);
        EtgMultiplayer.EtgMultiplayerPlugin waiting = new EtgMultiplayer.EtgMultiplayerPlugin();
        waiting.TestConfigureClient(2);
        waiting.TestQueuePendingViaRealSend(447, 2, 6, 11f, 10f, 1);
        if (deferred != null) waiting.TestReceive(deferred);
        waiting.TestTickRequests(0.2f, 20f);
        Check("i745-deferred-remains-pending-and-retries-without-any-receipt",
            waiting.TestPendingCount == 1 && waiting.TestDeferredAnswers == 1
            && waiting.TestSentRequests == 2 && waiting.TestSentReceipts == 0);

        // The two previous terminal kinds keep their own meanings. Kind 3 cannot close success or
        // unknown, and a cached unknown receipt must not be re-sent for a later Deferred packet.
        if (executed != null) client.TestReceive(executed);
        byte[] successReceipt = client.TestSentReceiptPacket(1);
        if (successReceipt != null)
        {
            byte[] wrongKind = (byte[])successReceipt.Clone();
            wrongKind[6] = 3;
            host.TestHostRequest(wrongKind);
        }
        Check("i745-kind-three-does-not-close-an-executed-result", host.TestAckRejected == 3
            && host.TestConfirmed == 1 && successReceipt != null && successReceipt[6] == 1);
        host.TestHostRequest(successReceipt);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        client.TestQueuePendingViaRealSend(450, 3, 7, 12f, 10f);
        host.TestFailNextExecution();
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] unknown = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        if (unknown != null) client.TestReceive(unknown);
        byte[] unknownReceipt = client.TestSentReceiptPacket(2);
        if (unknownReceipt != null)
        {
            byte[] wrongKind = (byte[])unknownReceipt.Clone();
            wrongKind[6] = 3;
            host.TestHostRequest(wrongKind);
        }
        Check("i745-kind-three-does-not-close-an-unknown-result", unknownReceipt != null
            && unknownReceipt[6] == 2 && host.TestAckRejected == 4 && host.TestConfirmed == 2);
        host.TestHostRequest(unknownReceipt);
        receiptsBefore = client.TestSentReceipts;
        reacksBefore = client.TestReacks;
        if (unknown != null)
        {
            byte[] delayedDeferral = (byte[])unknown.Clone();
            delayedDeferral[6] = 6;
            client.TestReceive(delayedDeferral);
        }
        Check("i745-deferred-never-replays-a-cached-unknown-receipt", host.TestConfirmed == 3
            && client.TestSentReceipts == receiptsBefore && client.TestReacks == reacksBefore);
    }

    // ---- C11: confirmation, shared consumers and terminal unknowns ---------------------------
    // P1.1: the first receipt is lost.  The authority keeps the record (its initiator never confirmed),
    // the pressure path re-sends it, and the initiator confirms again from its own recorded bytes -
    // without applying the shared result a second time - which frees the record.
    private static void ALostReceiptIsConfirmedAgainWithoutApplyingTwice()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "aaaa1111-1111-1111-1111-111111111111");
        host.TestCoopPosition(2, 10f, 10f);
        client.TestQueuePendingViaRealSend(450, 1, 7, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] first = host.TestAnswerAt(0);
        if (first != null) client.TestReceive(first);
        Check("c11-the-initiator-applies-and-confirms-but-the-host-heard-nothing",
            client.TestEscapeWorldHalves == 1 && client.TestSentReceipts == 1
            && host.TestConfirmed == 0 && host.TestAcknowledgements == 0);
        // The receipt is lost (it is never fed to the host).  Thirty-one more unconfirmed activations
        // fill the record exactly; the next one is deferred and the authority re-sends what nobody
        // confirmed.
        int answersBefore = host.TestBroadcastAnswers;
        for (int i = 0; i < 31; i++)
        {
            Time.unscaledTime = 0.5f + i * 0.5f;
            client.TestQueuePendingViaRealSend(450, (uint)(i + 2), 7, 12f, 10f);
            host.TestHostRequest(client.TestLastRequestBytes);
            byte[] answer = host.TestAnswerAt(answersBefore + i);
            if (answer != null) client.TestReceive(answer);
        }
        int halvesBefore = client.TestEscapeWorldHalves;
        long deferredBefore = host.TestDeferred;
        long resendsBefore = host.TestResends;
        long reacksBefore = client.TestReacks;
        long executedBefore = host.TestExecutedCount;
        Time.unscaledTime = 20f;
        client.TestQueuePendingViaRealSend(450, 40u, 7, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        Check("c11-a-full-record-defers-instead-of-dropping-an-unconfirmed-result",
            host.TestDeferred == deferredBefore + 1);
        Check("c11-the-deferral-re-sends-the-unconfirmed-results", host.TestResends > resendsBefore);
        byte[] replay = null;
        for (int i = answersBefore + 31; i < host.TestBroadcastAnswers; i++)
        {
            byte[] candidate = host.TestAnswerAt(i);
            if (candidate != null && candidate[5] == 1 && BitConverter.ToUInt32(candidate, 12) == 1u)
            {
                replay = candidate;
                break;
            }
        }
        Check("c11-the-lost-result-is-re-sent-under-pressure", replay != null);
        if (replay != null) client.TestReceive(replay);
        Check("c11-the-replay-is-confirmed-again", client.TestReacks == reacksBefore + 1);
        Check("c11-the-replay-applies-nothing-a-second-time",
            client.TestEscapeWorldHalves == halvesBefore);
        byte[] repeatedReceipt = client.TestSentReceiptPacket(0);
        Check("c11-the-repeated-receipt-names-its-owner-and-is-kind-one",
            repeatedReceipt != null && repeatedReceipt[25] == 2 && repeatedReceipt[6] == 1);
        long acksBefore = host.TestAcknowledgements;
        Check("c11-the-repeated-receipt-is-not-an-answer",
            repeatedReceipt != null && host.TestHostRequest(repeatedReceipt) == 0);
        Check("c11-the-repeated-receipt-releases-the-record",
            host.TestConfirmed == 1 && host.TestAcknowledgements == acksBefore + 1);
        Time.unscaledTime = 21f;
        client.TestQueuePendingViaRealSend(450, 41u, 7, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        Check("c11-the-freed-record-admits-the-next-activation",
            host.TestExecutedCount == executedBefore + 1 && host.TestDeferred == deferredBefore + 1);
    }

    // P1.2: the initiator confirmed, but another authenticated process still has to apply the shared
    // half of the result and its first delivery was refused.  The record must not be released yet, the
    // slow re-send must reach the consumer, and the shared effect must happen exactly once.
    private static void ASharedConsumerRefusalIsRecoveredExactlyOnce()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin other = new EtgMultiplayer.EtgMultiplayerPlugin();
        other.TestConfigureClient(3);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "bbbb2222-2222-2222-2222-222222222222");
        host.TestAddConsumerPeer(8, 3, "cccc3333-3333-3333-3333-333333333333");
        host.TestCoopPosition(2, 10f, 10f);
        host.TestWouldBlockSlotOnce(3);
        client.TestQueuePendingViaRealSend(447, 1, 6, 5f, 5f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] answer = host.TestAnswerAt(0);
        Check("c11-the-refused-shared-delivery-is-counted", host.TestAnswerWouldBlock == 1);
        if (answer != null)
        {
            client.TestReceive(answer);
            other.TestReceive(answer);
        }
        Check("c11-the-consumer-that-received-the-result-applies-it-once-and-confirms",
            other.TestHealApplied == 1 && other.TestSentReceipts == 1 && client.TestHealApplied == 1);
        byte[] ownerReceipt = client.TestSentReceiptPacket(0);
        Check("c11-the-owners-receipt-does-not-release-while-a-consumer-is-missing",
            ownerReceipt != null && host.TestHostRequest(ownerReceipt) == 0
            && host.TestConfirmed == 0 && host.TestAcknowledgements == 1);
        // Fill the record so the pressure path re-sends the unconfirmed result to the missing consumer.
        int answersBefore = host.TestBroadcastAnswers;
        for (int i = 0; i < 32; i++)
        {
            Time.unscaledTime = 0.5f + i * 0.5f;
            client.TestQueuePendingViaRealSend(447, (uint)(i + 2), 6, 5f, 5f);
            host.TestHostRequest(client.TestLastRequestBytes);
            byte[] extra = host.TestAnswerAt(answersBefore + i);
            if (extra != null) client.TestReceive(extra);
        }
        byte[] replay = null;
        for (int i = answersBefore + 32; i < host.TestBroadcastAnswers; i++)
        {
            byte[] candidate = host.TestAnswerAt(i);
            if (candidate != null && candidate[5] == 1 && BitConverter.ToUInt32(candidate, 12) == 1u)
            {
                replay = candidate;
                break;
            }
        }
        Check("c11-the-refused-consumer-is-re-sent-under-pressure", replay != null && host.TestResends >= 1);
        if (replay != null) other.TestReceive(replay);
        Check("c11-the-consumer-confirms-again-without-healing-twice",
            other.TestReacks == 1 && other.TestHealApplied == 1 && other.TestSentReceipts == 2);
        byte[] consumerReceipt = other.TestSentReceiptPacket(1);
        Check("c11-the-consumer-receipt-settles-the-record",
            consumerReceipt != null && host.TestHostRequestFrom(8, consumerReceipt) == 0
            && host.TestConfirmed == 1);
    }

    // P1.3/P1.4: an effect that threw is a terminal unknown - observable, confirmable and releasable,
    // never announced as executed - and a receipt that does not describe the record cannot release it.
    private static void ATerminalUnknownIsConfirmedAndMismatchedReceiptsAreRejected()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "dddd4444-4444-4444-4444-444444444444");
        host.TestCoopPosition(2, 10f, 10f);
        host.TestFailNextExecution();
        client.TestQueuePendingViaRealSend(450, 1, 7, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] unknown = host.TestAnswerAt(0);
        Check("c11-a-failed-effect-is-an-observable-terminal-unknown",
            host.TestUnknown == 1 && unknown != null && unknown[4] == 0x5E && unknown[5] == 0
            && unknown[6] == 7 && unknown[25] == 2);
        // Produce a genuine terminal receipt for another activation with the same owner
        // and ordinal. A result packet reused as a request would fail sender validation first.
        var other = new EtgMultiplayer.EtgMultiplayerPlugin();
        other.TestConfigureClient(2);
        // Hold the profile, point and receipt kind constant; only the local fixture item differs.
        PickupObjectDatabase.Items[453] = new TeleporterPrototypeItem { PickupObjectId = 453 };
        other.TestQueuePendingViaRealSend(453, 1, 7, 12f, 10f);
        other.TestDeliverRejectedAnswer(2, 453, 1, 7, 7);
        byte[] different = other.TestSentReceiptPacket(0);
        long invalidBeforeReceipt = host.TestInvalid; // The earlier execution failure is already counted.
        host.TestHostRequest(different);
        Check("c11-a-receipt-that-describes-another-activation-is-rejected",
            different != null && different.Length == 28 && different[5] == 2 && different[6] == 2
            && different[24] == 7 && different[25] == 2 && unknown != null
            && BitConverter.ToInt32(different, 8) != BitConverter.ToInt32(unknown, 8)
            && host.TestInvalid == invalidBeforeReceipt && host.TestAckRejected == 1 && host.TestConfirmed == 0);
        // The initiator's own terminal receipt says "I received the unknown" and releases the record.
        if (unknown != null) client.TestReceive(unknown);
        byte[] receipt = client.TestSentReceiptPacket(0);
        Check("c11-the-terminal-unknown-is-confirmed-with-kind-two",
            receipt != null && receipt[6] == 2 && receipt[25] == 2
            && host.TestHostRequest(receipt) == 0 && host.TestConfirmed == 1
            && client.TestEscapeWorldHalves == 0);
    }

    // ---- C12: recovery driven by the host tick, confirmation only after applying ----------------
    // A: the owner's receipt arrives, a shared consumer's delivery was refused, and no new activation
    // ever comes.  The host's own per-frame tick must re-send on its one-second cadence and the result
    // must settle only when the consumer confirms - exactly once.
    private static void TheHostTickRecoversARefusedConsumer()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin other = new EtgMultiplayer.EtgMultiplayerPlugin();
        other.TestConfigureClient(3);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "eeee5555-5555-5555-5555-555555555555");
        host.TestAddConsumerPeer(8, 3, "ffff6666-6666-6666-6666-666666666666");
        host.TestCoopPosition(2, 10f, 10f);
        host.TestWouldBlockSlotOnce(3);
        client.TestQueuePendingViaRealSend(447, 1, 6, 5f, 5f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] answer = host.TestAnswerAt(0);
        Check("c12-the-refused-consumer-delivery-is-counted", host.TestAnswerWouldBlock == 1);
        if (answer != null)
        {
            client.TestReceive(answer);
            other.TestReceive(answer);
        }
        Check("c12-the-receipt-is-sent-only-after-the-world-half-ran",
            client.TestSentReceipts == 1 && client.TestReceiptWorldHalves(0) == 1
            && client.TestHealApplied == 1 && other.TestHealApplied == 1);
        byte[] ownerReceipt = client.TestSentReceiptPacket(0);
        host.TestHostRequest(ownerReceipt);
        Check("c12-the-owners-receipt-alone-does-not-settle-the-result",
            host.TestConfirmed == 0 && host.TestAcknowledgements == 1);
        int sendsBefore = host.TestAnswerCountFor(1u);
        Time.unscaledTime = 0.5f;
        host.TestHostTick();
        Check("c12-the-tick-does-not-re-send-inside-the-cadence",
            host.TestAnswerCountFor(1u) == sendsBefore);
        Time.unscaledTime = 1.2f;
        host.TestHostTick();
        Check("c12-the-host-tick-re-sends-without-any-new-activation",
            host.TestAnswerCountFor(1u) == sendsBefore + 1 && host.TestResends >= 1);
        byte[] replay = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        if (replay != null) other.TestReceive(replay);
        Check("c12-the-consumer-re-confirms-the-re-sent-result", other.TestReacks == 1);
        Check("c12-the-shared-heal-still-happened-exactly-once", other.TestHealApplied == 1);
        Check("c12-the-consumer-repeated-its-own-receipt-bytes", other.TestSentReceipts == 2);
        byte[] consumerReceipt = other.TestSentReceiptPacket(1);
        host.TestHostRequestFrom(8, consumerReceipt);
        Check("c12-the-result-settles-only-when-its-consumer-confirms", host.TestConfirmed == 1);
        Check("c12-the-owner-still-counts-as-a-consumer",
            host.TestAcknowledgements == 2);
    }

    // C: a consumer that is merely missing from the peer map keeps its requirement; only a provable
    // rebind (a different connection incarnation on that slot) retires it.
    private static void AConsumerIsRetiredOnlyByAProvableRebind()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        Time.unscaledTime = 0f;
        host.TestConfigureHost(2, "aaaa7777-7777-7777-7777-777777777777");
        host.TestAddConsumerPeer(8, 3, "bbbb8888-8888-8888-8888-888888888888");
        host.TestCoopPosition(2, 10f, 10f);
        client.TestQueuePendingViaRealSend(447, 1, 6, 5f, 5f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] answer = host.TestAnswerAt(0);
        if (answer != null) client.TestReceive(answer);
        host.TestHostRequest(client.TestSentReceiptPacket(0));
        Check("c12-a-missing-consumer-keeps-the-result-unconfirmed",
            host.TestConfirmed == 0);
        // The consumer's connection is provably a different process now: the requirement retires.
        host.TestAddConsumerPeer(8, 3, "cccc9999-9999-9999-9999-999999999999");
        Time.unscaledTime = 2f;
        host.TestHostTick();
        Check("c12-a-provably-rebound-consumer-retires-and-settles-the-result",
            host.TestConfirmed == 1);
    }

    // B/D: an answer this process cannot apply yet is never confirmed, and a deferred activation
    // survives a capacity wait far past the ordinary abandon window instead of being dropped.
    private static void UnappliableResultsWaitAndDeferralsDoNotExpire()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "dddd1111-1111-1111-1111-111111111111");
        host.TestCoopPosition(2, 10f, 10f);
        client.TestQueuePendingViaRealSend(450, 1, 7, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] answer = host.TestAnswerAt(0);
        // A malformed answer (non-finite point) is never applied, so it is never confirmed.
        byte[] malformed = (byte[])answer.Clone();
        BitConverter.GetBytes(float.NaN).CopyTo(malformed, 16);
        long receiptsBefore = client.TestSentReceipts;
        client.TestReceive(malformed);
        Check("c12-an-answer-that-cannot-be-applied-is-not-confirmed",
            client.TestSentReceipts == receiptsBefore && client.TestEscapeWorldHalves == 0);
        // A receipt with an undefined kind claims nothing and releases nothing.
        if (answer != null) client.TestReceive(answer);
        byte[] receipt = client.TestSentReceiptPacket(0);
        byte[] undefinedKind = (byte[])receipt.Clone();
        undefinedKind[6] = 4;
        long rejectedBefore = host.TestAckRejected;
        host.TestHostRequest(undefinedKind);
        Check("c12-an-undefined-receipt-kind-is-rejected",
            host.TestAckRejected == rejectedBefore + 1 && host.TestConfirmed == 0);
        Check("c12-the-real-receipt-still-confirms", host.TestHostRequest(receipt) == 0
            && host.TestConfirmed == 1);
        // D: thirty-two unconfirmed results fill the record; the next activation is deferred, and it is
        // still retrying long after the ordinary six-second window - and completes once space exists.
        int answersBefore = host.TestBroadcastAnswers;
        for (int i = 0; i < 32; i++)
        {
            Time.unscaledTime = 1f + i * 0.5f;
            client.TestQueuePendingViaRealSend(450, (uint)(i + 2), 7, 12f, 10f);
            int answersWas = host.TestBroadcastAnswers;
            host.TestHostRequest(client.TestLastRequestBytes);
            // Answers are broadcast, so the initiator really learns what the authority decided - including
            // the deferral that tells it to keep waiting instead of giving up.
            for (int a = answersWas; a < host.TestBroadcastAnswers; a++)
                client.TestReceive(host.TestAnswerAt(a));
        }
        Time.unscaledTime = 20f;
        long deferredBefore = host.TestDeferred;
        long executedBefore = host.TestExecutedCount;
        client.TestQueuePendingViaRealSend(450, 40u, 7, 12f, 10f);
        int before40 = host.TestBroadcastAnswers;
        host.TestHostRequest(client.TestLastRequestBytes);
        for (int a = before40; a < host.TestBroadcastAnswers; a++)
            client.TestReceive(host.TestAnswerAt(a));
        Check("c12-a-full-record-defers-the-next-activation", host.TestDeferred == deferredBefore + 1);
        int requestsBefore = client.TestSentRequests;
        client.TestTickRequests(0.2f, 32f);
        Check("c12-the-deferred-activation-is-still-retrying-after-six-seconds",
            client.TestPendingCount >= 1 && client.TestSentRequests > requestsBefore);
        // Space is made the only legitimate way - the initiator confirms a result it really holds - and
        // the retransmitted deferral is admitted instead of expiring with the native consumption lost.
        long confirmedBefore = host.TestConfirmed;
        // A receipt for a result that is still held by the authority confirms it - and a confirmed record
        // is the only thing the authority may reclaim to make room.
        host.TestHostRequest(client.TestSentReceiptPacket((int)client.TestSentReceipts - 1));
        int sentBefore = client.TestSentRequests;
        client.TestTickRequests(0.2f, 33f);
        for (int i = sentBefore; i < client.TestSentRequests; i++)
            host.TestHostRequest(client.TestSentRequestPacket(i));
        Check("c12-the-capacity-wait-is-recovered-not-dropped",
            host.TestExecutedCount > executedBefore && host.TestConfirmed > confirmedBefore);
        Diag("c12-D4 executed=" + host.TestExecutedCount + "/" + executedBefore
            + " confirmed=" + host.TestConfirmed + "/" + confirmedBefore
            + " deferred=" + host.TestDeferred + " evicted=" + host.TestAnswerEvicted
            + " fed=" + (client.TestSentRequests - sentBefore) + " pending=" + client.TestPendingCount
            + " deferredAnswers=" + client.TestDeferredAnswers
            + " conflicts=" + host.TestConflicts + " unknown=" + host.TestUnknown
            + " lastReject=" + host.TestLastReject + " accepted=" + host.TestAcceptedCount
            + " sentReceipts=" + client.TestSentReceipts);
        Diag("c12-D executed=" + host.TestExecutedCount + "/" + executedBefore
            + " confirmed=" + host.TestConfirmed + "/" + confirmedBefore
            + " deferred=" + host.TestDeferred + " sent=" + client.TestSentRequests + "/" + sentBefore
            + " pending=" + client.TestPendingCount + " resends=" + host.TestResends);
    }

    // C13-A: the strike's local presentation is a shared half of the result - every process that can
    // show it is a consumer - and a refused delivery or a lost receipt is repeated without the effect
    // ever being presented twice.
    private static void SharedPresentationConsumersReceiveTheResultExactlyOnce()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin other = new EtgMultiplayer.EtgMultiplayerPlugin();
        other.TestConfigureClient(3);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "31313131-3131-3131-3131-313131313131");
        host.TestAddConsumerPeer(8, 3, "32323232-3232-3232-3232-323232323232");
        host.TestCoopPosition(2, 10f, 10f);
        int vfxBefore = client.TestInstantiations;
        host.TestWouldBlockSlotOnce(3);
        client.TestQueuePendingViaRealSend(449, 1, 1, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        Check("c13-every-presenting-process-is-a-consumer-of-the-strike-result",
            host.TestAnswerConsumers(0) == 2);
        Check("c13-the-refused-presentation-delivery-is-counted", host.TestAnswerWouldBlock == 1);
        byte[] answer = host.TestAnswerAt(0);
        if (answer != null) client.TestReceive(answer);
        Check("c13-the-initiator-presents-its-own-strike-once",
            client.TestInstantiations == vfxBefore + 1 && client.TestPresentationPlayed == 1);
        host.TestHostRequest(client.TestSentReceiptPacket(0));
        Check("c13-the-owners-receipt-alone-does-not-settle-the-strike", host.TestConfirmed == 0);
        int sendsBefore = host.TestAnswerCountFor(1u);
        Time.unscaledTime = 1.2f;
        host.TestHostTick();
        Check("c13-the-tick-re-sends-the-strike-to-the-process-that-missed-it",
            host.TestAnswerCountFor(1u) == sendsBefore + 1);
        byte[] replay = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        if (replay != null) other.TestReceive(replay);
        Check("c13-the-consumer-presents-the-strike-once",
            other.TestInstantiations == vfxBefore + 2 && other.TestPresentationPlayed == 1);
        if (replay != null) other.TestReceive(replay);
        Check("c13-a-repeated-delivery-never-presents-the-effect-twice",
            other.TestInstantiations == vfxBefore + 2 && other.TestReacks >= 1);
        host.TestHostRequestFrom(8, other.TestSentReceiptPacket((int)other.TestSentReceipts - 1));
        Check("c13-the-strike-result-settles-when-every-presenting-process-confirmed",
            host.TestConfirmed == 1);
    }

    // C13-B: a seat that changed hands is a different process, so neither the recorded result nor a
    // receipt that describes it may be accepted from the new identity.
    private static void StaleIdentityDeliveriesAndConfirmationsAreRefused()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "41414141-4141-4141-4141-414141414141");
        host.TestAddConsumerPeer(8, 3, "42424242-4242-4242-4242-424242424242");
        host.TestCoopPosition(2, 10f, 10f);
        client.TestQueuePendingViaRealSend(447, 1, 6, 5f, 5f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] answer = host.TestAnswerAt(0);
        if (answer != null) client.TestReceive(answer);
        byte[] ownerReceipt = client.TestSentReceiptPacket(0);
        // The owner's own confirmation is legitimate and is accepted first; the consumer is still bound
        // and has not confirmed, so nothing is settled yet.
        host.TestHostRequest(ownerReceipt);
        Check("c13-the-owners-receipt-is-accepted-while-a-consumer-is-missing",
            host.TestConfirmed == 0 && host.TestAcknowledgements == 1);
        // The seat is now held by a different process: its old-effect requirement retires, and a receipt
        // that arrives on that new connection cannot release a record that belongs to the old identity.
        var consumer = new EtgMultiplayer.EtgMultiplayerPlugin();
        consumer.TestConfigureClient(3);
        consumer.TestReceive(answer);
        byte[] delayed = consumer.TestSentReceiptPacket(0);
        host.TestRebindConsumer(8, "43434343-4343-4343-4343-434343434343");
        host.TestHostRequestFrom(8, ownerReceipt);
        Check("c13-wrong-sender-stops-before-confirmation", host.TestInvalid == 1 && host.TestAckRejected == 0);
        host.TestHostRequestFrom(8, delayed);
        Check("c13-a-receipt-from-a-stale-identity-is-rejected",
            delayed != null && delayed[5] == 3 && delayed[25] == 2 && host.TestInvalid == 1
            && host.TestAckRejected == 1 && host.TestAcknowledgements == 1 && host.TestConfirmed == 0);
        int sendsBefore = host.TestAnswerCountFor(1u);
        Time.unscaledTime = 1.2f;
        host.TestHostTick();
        Check("c13-a-stale-identity-is-not-delivered-the-old-result",
            host.TestAnswerCountFor(1u) == sendsBefore && host.TestStaleIdentity >= 1);
        Check("c13-the-provably-rebound-consumer-retires-and-settles-the-result",
            host.TestConfirmed == 1);
    }

    // C13-C: only the real roster can retire a consumer.  A dropped socket keeps the seat (the
    // participant is still there), while an explicit departure proves the seat is gone.
    private static void ASeatIsRetiredOnlyByAProvableDeparture()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "61616161-6161-6161-6161-616161616161");
        host.TestAddConsumerPeer(8, 3, "62626262-6262-6262-6262-626262626262");
        host.TestSeatHoldsSlot(3, "62626262-6262-6262-6262-626262626262");
        host.TestCoopPosition(2, 10f, 10f);
        client.TestQueuePendingViaRealSend(447, 1, 6, 5f, 5f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] answer = host.TestAnswerAt(0);
        if (answer != null) client.TestReceive(answer);
        host.TestHostRequest(client.TestSentReceiptPacket(0));
        // The consumer's socket dropped, but the roster still seats it: nothing may be assumed.
        host.TestRemoveConsumerPeer(8);
        Time.unscaledTime = 1.2f;
        host.TestHostTick();
        Check("c13-a-dropped-socket-keeps-the-seat-and-the-result-unsettled",
            host.TestParticipantCount == 1 && host.TestConfirmed == 0);
        // The participant left for good: the seat is provably gone and only now does it retire.
        host.TestReleaseSeat(3);
        Time.unscaledTime = 2.4f;
        host.TestHostTick();
        Check("c13-an-explicit-departure-retires-the-seat-and-settles-the-result",
            host.TestParticipantCount == 0 && host.TestConfirmed == 1);
    }

    // C13-D: an activation whose answer never arrived keeps retrying after the fast budget runs out -
    // the native consumption already happened, so it is never dropped and never refunded.
    private static void UnresolvedRequestsKeepRetryingInsteadOfExpiring()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;
        client.TestQueuePendingViaRealSend(450, 1, 7, 12f, 10f);
        // The bounded fast retry is spent: every tick re-sends until the attempt budget runs out.
        for (int i = 1; i <= 9; i++)
        {
            Time.unscaledTime = 0.2f * i;
            client.TestTickRequests(0.016f, 0.2f * i);
        }
        int sentBefore = client.TestSentRequests;
        Check("c13-a-request-past-the-fast-budget-stays-pending",
            client.TestPendingCount == 1 && client.TestUnresolved >= 1);
        Time.unscaledTime = 2.4f;
        client.TestTickRequests(0.016f, 2.4f);
        Check("c13-the-unresolved-request-is-not-dropped-by-the-tick",
            client.TestSentRequests == sentBefore && client.TestPendingCount == 1);
        Time.unscaledTime = 2.8f;
        client.TestTickRequests(0.016f, 2.8f);
        Check("c13-the-unresolved-request-goes-on-retrying",
            client.TestPendingCount == 1 && client.TestSentRequests > sentBefore);
        // A real outcome still ends it: the authority answers and the request retires normally.
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "71717171-7171-7171-7171-717171717171");
        host.TestCoopPosition(2, 10f, 10f);
        host.TestHostRequest(client.TestSentRequestPacket(client.TestSentRequests - 1));
        byte[] answer = host.TestAnswerAt(0);
        if (answer != null) client.TestReceive(answer);
        Check("c13-the-real-outcome-still-ends-the-unresolved-request",
            client.TestPendingCount == 0 && client.TestEscapeWorldHalves == 1);
    }

    // C13-E: the local half reports whether it really dealt with the result.  A process that could not
    // apply it does not confirm; the authority's re-send lands it exactly once; a result whose asset
    // cannot exist on this process is closed as a semantic terminal instead of retrying forever.
    private static void LocalOutcomesGateTheirOwnConfirmation()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "81818181-8181-8181-8181-818181818181");
        host.TestCoopPosition(2, 10f, 10f);
        client.TestQueuePendingViaRealSend(450, 1, 7, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] answer = host.TestAnswerAt(0);
        client.TestWorldNotReadyOnce();
        if (answer != null) client.TestReceive(answer);
        Check("c13-an-outcome-that-could-not-be-applied-is-not-confirmed",
            client.TestSentReceipts == 0 && client.TestPresentationFailed == 1
            && client.TestEscapeWorldHalves == 0);
        if (answer != null) client.TestReceive(answer);
        Check("c13-the-re-sent-outcome-is-applied-exactly-once-on-retry",
            client.TestEscapeWorldHalves == 1 && client.TestPresentationFailed == 1);
        Check("c13-the-retried-outcome-is-confirmed-only-then", client.TestSentReceipts == 1);
        // A presentation that could not be created here is not confirmed; the authority's re-send lands
        // it once, and only then is it confirmed.
        int presentsBefore = client.TestInstantiations;
        client.TestFailNextInstantiate();
        client.TestQueuePendingViaRealSend(449, 2, 1, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] strikeAnswer = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        if (strikeAnswer != null) client.TestReceive(strikeAnswer);
        Check("c13-a-presentation-that-could-not-be-created-is-not-confirmed",
            client.TestPresentationFailed >= 1 && client.TestInstantiations == presentsBefore
            && client.TestSentReceipts == 1);
        if (strikeAnswer != null) client.TestReceive(strikeAnswer);
        Check("c13-the-re-sent-strike-is-presented-once-and-confirmed",
            client.TestInstantiations == presentsBefore + 1 && client.TestSentReceipts == 2);
        // A result whose presentation asset does not exist on this process can never be applied here:
        // it is a semantic terminal (counted, closed) rather than an unbounded retry.  The authority
        // executed it while the asset still existed, so only this process's half is missing.
        // The authority executed it while the asset still existed, so only this process's half is
        // missing; the acceptance interval has to have passed for the next activation to be admitted.
        Time.unscaledTime = 2f;
        client.TestQueuePendingViaRealSend(449, 3, 1, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] assetlessAnswer = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        client.TestClearStrikeAsset(449);
        if (assetlessAnswer != null) client.TestReceive(assetlessAnswer);
        Check("c13-a-missing-presentation-asset-is-a-terminal-not-a-retry",
            client.TestStrikeSuppressed >= 1 && client.TestInstantiations == presentsBefore + 1
            && client.TestSentReceipts == 3);
    }

    // C13-E (profile 10): the second profile whose answer carries a destination the authority resolved
    // itself.  The request's own point is provably not the applied point, a repeated request replays the
    // recorded bytes, and the world half runs exactly once per recorded outcome.
    private static void TheRopeResultCarriesItsResolvedDestinationAndReplaysVerbatim()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(300, 400);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "91919191-9191-9191-9191-919191919191");
        host.TestCoopPosition(2, 10f, 10f);
        client.TestQueuePendingViaRealSend(450, 1, 10, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] first = host.TestAnswerAt(0);
        Check("c13-the-rope-answer-is-the-executed-result-for-its-owner",
            first != null && first[5] == 1 && first[25] == 2 && first[24] == 10);
        Check("c13-the-rope-answer-carries-the-resolved-room-not-the-request-point",
            first != null && BitConverter.ToSingle(first, 16) == 300f
            && BitConverter.ToSingle(first, 20) == 400f && host.TestExecutedCount == 1);
        RoomHandler shop = GameManager.Instance.Dungeon.data.rooms[1];
        Check("rope-request-unlocks-the-shop", shop.upstreamUnlocks == 1);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] replay = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        Check("c13-the-repeated-rope-request-replays-the-recorded-bytes",
            replay != null && first != null && SameBytes(first, replay));
        Check("c13-the-repeated-rope-request-never-runs-the-world-half-again",
            host.TestExecutedCount == 1 && host.TestAnswerCountFor(1u) == 2);
        if (first != null) client.TestReceive(first);
        Check("c13-the-rope-moves-the-initiator-to-the-resolved-room",
            client.TestRopeWorldHalves == 1 && client.TestRopeDestinationX == 300f
            && client.TestRopeDestinationY == 400f && client.TestSentReceipts == 1);
        Check("rope-replay-and-client-delivery-do-not-unlock-again", shop.upstreamUnlocks == 1);
    }

    // C14: the authoritative entry point reports whether any effect ran, so a profile whose own
    // preflight refused is never announced as "executed at the request point"; and profile 9, which no
    // earlier round drove, runs its real branch on the authority - the answer carries the object's own
    // position (not the request's), a repeat replays the recorded bytes, and a delivered outcome is
    // applied on this process exactly once.
    private static void TheAuthorityOnlyAnnouncesWhatItApplied()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(300, 400);
        Time.unscaledTime = 0f;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "a1a1a1a1-a1a1-a1a1-a1a1-a1a1a1a1a1a1");
        host.TestCoopPosition(2, 10f, 10f);
        client.TestQueuePendingViaRealSend(451, 1, 9, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] placed = host.TestAnswerAt(0);
        Check("c14-the-room-object-answer-is-the-executed-result",
            placed != null && placed[5] == 1 && placed[24] == 9 && placed[25] == 2);
        Check("c14-the-room-object-answer-carries-the-placed-cells-position",
            placed != null && BitConverter.ToSingle(placed, 16) == 14f
            && BitConverter.ToSingle(placed, 20) == 13f && host.TestExecutedCount == 1);
        Check("c14-the-room-object-answer-is-not-the-request-point",
            placed != null && (BitConverter.ToSingle(placed, 16) != 12f
            || BitConverter.ToSingle(placed, 20) != 10f));
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] placedReplay = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        Check("c14-the-repeated-room-object-request-replays-the-recorded-bytes",
            placed != null && placedReplay != null && SameBytes(placed, placedReplay));
        Check("c14-the-repeated-room-object-request-creates-no-second-object",
            host.TestExecutedCount == 1);
        if (placed != null) client.TestReceive(placed);
        Check("c14-the-room-object-outcome-applies-nothing-to-a-body",
            client.TestTeleports == 0 && client.TestSentReceipts == 1);
        // A replay of an outcome this process already applied is answered from the recorded receipt
        // bytes instead of applying anything a second time.
        if (placed != null) client.TestReceive(placed);
        Check("c14-a-completed-outcome-is-never-applied-twice",
            client.TestTeleports == 0 && client.TestSentReceipts == 2 && client.TestReacks == 1);
        // The escape profile is the one whose local half moves a body: applied once, and a repeat of the
        // recorded bytes is not a second teleport.
        Time.unscaledTime = 2f;
        client.TestQueuePendingViaRealSend(450, 3, 7, 12f, 10f);
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] escape = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        if (escape != null) client.TestReceive(escape);
        Check("c14-the-escape-outcome-teleports-the-initiator-once",
            client.TestTeleports == 1 && client.TestSentReceipts == 3);
        if (escape != null) client.TestReceive(escape);
        Check("c14-a-completed-escape-is-not-teleported-twice",
            client.TestTeleports == 1 && client.TestSentReceipts == 4);
        // An item whose own prefab field is empty in this build: the preflight accepts it (the cell
        // exists), the effect applies nothing, and no answer may claim the request point ran.
        Time.unscaledTime = 2f;
        client.TestQueuePendingViaRealSend(452, 4, 9, 12f, 10f);
        int answersBefore = host.TestBroadcastAnswers;
        host.TestHostRequest(client.TestLastRequestBytes);
        byte[] refused = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        Check("c14-a-refused-room-object-is-not-announced-as-executed",
            host.TestBroadcastAnswers == answersBefore + 1 && refused != null && refused[5] == 0
            && refused[6] == 7);
        Check("c14-the-refusal-is-recorded-as-unknown-and-never-executed",
            host.TestUnknown == 1 && host.TestExecutedCount == 2);
        host.TestHostRequest(client.TestLastRequestBytes);
        Check("c14-the-refused-ordinal-replays-its-terminal-unknown",
            host.TestExecutedCount == 2 && host.TestUnknown == 1
            && host.TestAnswerAt(host.TestBroadcastAnswers - 1)[6] == 7);
    }

    // #911: submit through the real three-argument overload; observe transport output, not retry fields.
    // Cooldowns, native world actions and Steam transport remain fixture boundaries.
    private static void SubmittedRequestsStartOnTheFastCadence()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;
        uint ordinal = client.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(450), 7,
            new Vector2(12f, 10f));
        byte[] request = client.TestSentRequestPacket(0);
        Check("i911-submit-allocates-and-sends-the-concrete-activation", ordinal == 1
            && client.TestPendingCount == 1 && client.TestSentRequests == 1
            && client.TestSentRequestTime(0) == 0f && request != null && request.Length == 28
            && request[4] == 0x5B && request[5] == 2 && BitConverter.ToInt32(request, 8) == 450
            && BitConverter.ToUInt32(request, 12) == ordinal && request[24] == 7
            && request[26] == 0 && BitConverter.ToSingle(request, 16) == 12f
            && BitConverter.ToSingle(request, 20) == 10f);
        Diag("i911-fast submit count=" + client.TestSentRequests + " time="
            + client.TestSentRequestTime(0) + " ordinal=" + ordinal);
        client.TestTickRequests(0.14f, 0.14f);
        Check("i911-first-fast-retry-waits-before-150ms", client.TestSentRequests == 1);
        Diag("i911-fast tick=0.14 count=" + client.TestSentRequests + " lastSend="
            + client.TestSentRequestTime(client.TestSentRequests - 1));
        client.TestTickRequests(0.02f, 0.16f);
        Check("i911-first-fast-retry-sends-after-150ms", client.TestSentRequests == 2
            && client.TestSentRequestTime(1) == 0.16f
            && SameBytes(request, client.TestSentRequestPacket(1)));
        client.TestTickRequests(0.14f, 0.30f);
        Check("i911-second-fast-retry-waits-before-150ms", client.TestSentRequests == 2);
        Diag("i911-fast tick=0.30 count=" + client.TestSentRequests + " lastSend="
            + client.TestSentRequestTime(client.TestSentRequests - 1));
        client.TestTickRequests(0.02f, 0.32f);
        Check("i911-second-fast-retry-preserves-payload-and-pending", client.TestSentRequests == 3
            && client.TestSentRequestTime(2) == 0.32f
            && SameBytes(request, client.TestSentRequestPacket(2))
            && client.TestPendingCount == 1 && client.TestPendingOrdinal(0) == ordinal);
        Diag("i911-fast tick=0.32 count=" + client.TestSentRequests + " lastSend="
            + client.TestSentRequestTime(client.TestSentRequests - 1) + " ordinal=" + ordinal);
    }

    private static void AttemptBudgetKeepsEverySubsequentRetrySlow()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;
        uint ordinal = client.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(450), 7,
            new Vector2(12f, 10f));
        byte[] request = client.TestSentRequestPacket(0);
        for (int attempt = 2; attempt <= 8; attempt++)
        {
            float now = (attempt - 1) * 0.2f;
            client.TestTickRequests(0.2f, now);
            Check("i911-attempt-budget-fast-send-" + attempt, client.TestSentRequests == attempt
                && client.TestPendingAttempts(0) == attempt
                && client.TestSentRequestTime(attempt - 1) == now
                && SameBytes(request, client.TestSentRequestPacket(attempt - 1)));
            Diag("i911-attempt fast tick=" + now + " count=" + client.TestSentRequests
                + " lastSend=" + client.TestSentRequestTime(client.TestSentRequests - 1)
                + " ordinal=" + ordinal);
        }
        float previous = 1.6f;
        client.TestTickRequests(0.2f, previous);
        Check("i911-attempt-budget-transition-keeps-the-submitted-request", ordinal == 1
            && client.TestSentRequests == 8 && client.TestUnresolved == 1
            && client.TestPendingCount == 1 && client.TestPendingItemId(0) == 450
            && client.TestPendingOrdinal(0) == ordinal && client.TestPendingProfile(0) == 7);
        for (int interval = 1; interval <= 4; interval++)
        {
            int before = 7 + interval;
            client.TestTickRequests(0.2f, previous + 0.2f);
            Check("i911-attempt-slow-" + interval + "-no-send-at-200ms", client.TestSentRequests == before);
            Diag("i911-attempt slow=" + interval + " tick=" + Time.unscaledTime
                + " count=" + client.TestSentRequests + " lastSend="
                + client.TestSentRequestTime(client.TestSentRequests - 1));
            client.TestTickRequests(0.79f, previous + 0.99f);
            Check("i911-attempt-slow-" + interval + "-no-send-at-990ms", client.TestSentRequests == before);
            Diag("i911-attempt slow=" + interval + " tick=" + Time.unscaledTime
                + " count=" + client.TestSentRequests + " lastSend="
                + client.TestSentRequestTime(client.TestSentRequests - 1));
            float due = previous + 1f;
            client.TestTickRequests(0.01f, due);
            Check("i911-attempt-slow-" + interval + "-one-send-at-1s", client.TestSentRequests == before + 1
                && client.TestSentRequestTime(before) == due);
            byte[] sent = client.TestSentRequestPacket(client.TestSentRequests - 1);
            Check("i911-attempt-slow-" + interval + "-same-activation-stays-pending",
                SameBytes(request, sent) && sent != null && BitConverter.ToInt32(sent, 8) == 450
                && BitConverter.ToUInt32(sent, 12) == ordinal && sent[24] == 7
                && BitConverter.ToSingle(sent, 16) == 12f && BitConverter.ToSingle(sent, 20) == 10f
                && client.TestPendingCount == 1 && client.TestPendingOrdinal(0) == ordinal);
            Diag("i911-attempt slow=" + interval + " tick=" + due + " count="
                + client.TestSentRequests + " lastSend="
                + client.TestSentRequestTime(client.TestSentRequests - 1) + " packet="
                + (sent == null ? "null" : BitConverter.ToString(sent)));
            previous = due;
        }
    }

    private static void TimeBudgetKeepsEverySubsequentRetrySlow()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        Time.unscaledTime = 0f;
        uint ordinal = client.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(450), 7,
            new Vector2(12f, 10f));
        byte[] request = client.TestSentRequestPacket(0);
        Check("i911-time-budget-starts-with-only-the-real-first-send", ordinal == 1
            && client.TestSentRequests == 1 && client.TestPendingAttempts(0) == 1);
        // No intermediate retry ticks: the product's own six-second deadline, not the attempt count,
        // must move this activation to the slow cadence.
        float previous = 6.1f;
        client.TestTickRequests(6.1f, previous);
        Check("i911-time-budget-transition-does-not-send-or-retire", client.TestSentRequests == 1
            && client.TestUnresolved == 1 && client.TestPendingCount == 1
            && client.TestPendingOrdinal(0) == ordinal);
        for (int interval = 1; interval <= 4; interval++)
        {
            int before = interval;
            client.TestTickRequests(0.2f, previous + 0.2f);
            Check("i911-time-slow-" + interval + "-no-send-at-200ms", client.TestSentRequests == before);
            Diag("i911-time slow=" + interval + " tick=" + Time.unscaledTime
                + " count=" + client.TestSentRequests + " lastSend="
                + client.TestSentRequestTime(client.TestSentRequests - 1));
            client.TestTickRequests(0.79f, previous + 0.99f);
            Check("i911-time-slow-" + interval + "-no-send-at-990ms", client.TestSentRequests == before);
            Diag("i911-time slow=" + interval + " tick=" + Time.unscaledTime
                + " count=" + client.TestSentRequests + " lastSend="
                + client.TestSentRequestTime(client.TestSentRequests - 1));
            float due = previous + 1f;
            client.TestTickRequests(0.01f, due);
            Check("i911-time-slow-" + interval + "-one-send-at-1s", client.TestSentRequests == before + 1
                && client.TestSentRequestTime(before) == due);
            byte[] sent = client.TestSentRequestPacket(client.TestSentRequests - 1);
            Check("i911-time-slow-" + interval + "-same-activation-stays-pending",
                SameBytes(request, sent) && sent != null && BitConverter.ToInt32(sent, 8) == 450
                && BitConverter.ToUInt32(sent, 12) == ordinal && sent[24] == 7
                && BitConverter.ToSingle(sent, 16) == 12f && BitConverter.ToSingle(sent, 20) == 10f
                && client.TestPendingCount == 1 && client.TestPendingItemId(0) == 450
                && client.TestPendingOrdinal(0) == ordinal && client.TestPendingProfile(0) == 7);
            Diag("i911-time slow=" + interval + " tick=" + due + " count="
                + client.TestSentRequests + " lastSend="
                + client.TestSentRequestTime(client.TestSentRequests - 1) + " packet="
                + (sent == null ? "null" : BitConverter.ToString(sent)));
            previous = due;
        }
    }

    private static void HostDeferredRestoresFastRetriesAndARealOutcomeEndsThem()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "91100001-1111-1111-1111-111111111111");
        host.TestCoopPosition(2, 10f, 10f);
        // Deliver the 32 real outcomes to their owner but lose every receipt. The client has no old
        // pending requests; the authority still holds 32 unconfirmed records and will really defer 33.
        bool filled = true;
        for (int activation = 1; activation <= 32; activation++)
        {
            Time.unscaledTime = (activation - 1) * 0.5f;
            uint submitted = client.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(450), 7,
                new Vector2(12f, 10f));
            int answerIndex = host.TestBroadcastAnswers;
            int answers = host.TestHostRequest(client.TestSentRequestPacket(client.TestSentRequests - 1));
            byte[] answer = host.TestAnswerAt(answerIndex);
            if (answer != null) client.TestReceive(answer);
            filled &= submitted == (uint)activation && answers == 1 && answer != null
                && answer[5] == 1 && BitConverter.ToUInt32(answer, 12) == submitted
                && client.TestPendingCount == 0 && client.TestSentReceipts == activation;
        }
        Check("i911-deferred-setup-holds-32-real-unconfirmed-outcomes", filled
            && host.TestAnswerCacheSize == 32 && host.TestConfirmed == 0 && host.TestExecutedCount == 32);
        Time.unscaledTime = 16f;
        uint ordinal = client.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(450), 7,
            new Vector2(12f, 10f));
        byte[] request = client.TestSentRequestPacket(client.TestSentRequests - 1);
        client.TestTickRequests(6.1f, 22.1f);
        client.TestTickRequests(1f, 23.1f);
        Check("i911-deferred-control-first-enters-the-slow-cadence", ordinal == 33
            && client.TestSentRequests == 34 && client.TestSentRequestTime(33) == 23.1f
            && client.TestUnresolved == 1 && client.TestPendingCount == 1);
        int beforeDeferred = host.TestBroadcastAnswers;
        host.TestHostRequest(client.TestSentRequestPacket(client.TestSentRequests - 1));
        byte[] deferred = null;
        for (int i = beforeDeferred; i < host.TestBroadcastAnswers; i++)
        {
            byte[] answer = host.TestAnswerAt(i);
            if (answer != null && answer[5] == 0 && answer[6] == 6
                && BitConverter.ToUInt32(answer, 12) == ordinal) deferred = answer;
        }
        Check("i911-host-really-builds-deferred-for-the-slow-activation", deferred != null
            && deferred[4] == 0x5E && deferred[25] == 2 && deferred[24] == 7
            && BitConverter.ToInt32(deferred, 8) == 450 && host.TestDeferred == 1
            && host.TestExecutedCount == 32);
        if (deferred != null) client.TestReceive(deferred);
        Check("i911-host-deferred-keeps-pending-without-a-terminal-receipt",
            client.TestPendingCount == 1 && client.TestPendingOrdinal(0) == ordinal
            && client.TestDeferredAnswers == 1 && client.TestSentReceipts == 32);
        int sentBefore = client.TestSentRequests;
        float previous = Time.unscaledTime;
        // Ten retries protect the existing explicit-Deferred policy: deferred stays true, so it does
        // not re-enter the ordinary eight-attempt budget and silently switch back to slow retries.
        for (int retry = 1; retry <= 10; retry++)
        {
            client.TestTickRequests(0.14f, previous + 0.14f);
            Check("i911-host-deferred-fast-" + retry + "-waits-before-150ms",
                client.TestSentRequests == sentBefore + retry - 1);
            Diag("i911-deferred fast=" + retry + " tick=" + Time.unscaledTime
                + " count=" + client.TestSentRequests + " lastSend="
                + client.TestSentRequestTime(client.TestSentRequests - 1));
            float due = previous + 0.16f;
            client.TestTickRequests(0.02f, due);
            byte[] sent = client.TestSentRequestPacket(client.TestSentRequests - 1);
            Check("i911-host-deferred-fast-" + retry + "-sends-the-same-activation",
                client.TestSentRequests == sentBefore + retry
                && client.TestSentRequestTime(sentBefore + retry - 1) == due && SameBytes(request, sent)
                && client.TestPendingCount == 1 && client.TestPendingOrdinal(0) == ordinal);
            Diag("i911-deferred fast=" + retry + " tick=" + due + " count=" + client.TestSentRequests
                + " lastSend=" + client.TestSentRequestTime(client.TestSentRequests - 1) + " packet="
                + (sent == null ? "null" : BitConverter.ToString(sent)));
            previous = due;
        }
        // One genuine receipt frees capacity; only the authority's actual executed answer may end 33.
        host.TestHostRequest(client.TestSentReceiptPacket(0));
        Check("i911-real-receipt-frees-one-host-record", host.TestConfirmed == 1);
        int beforeOutcome = host.TestBroadcastAnswers;
        int outcomeAnswers = host.TestHostRequest(client.TestSentRequestPacket(client.TestSentRequests - 1));
        byte[] outcome = host.TestAnswerAt(beforeOutcome);
        Check("i911-authority-executes-the-deferred-activation-once-space-exists", outcomeAnswers == 1
            && outcome != null && outcome[5] == 1 && outcome[25] == 2
            && BitConverter.ToUInt32(outcome, 12) == ordinal && host.TestExecutedCount == 33);
        if (outcome != null) client.TestReceive(outcome);
        Check("i911-real-host-outcome-retires-the-same-pending", client.TestPendingCount == 0
            && client.TestSentReceipts == 33 && client.TestEscapeWorldHalves == 33);
        sentBefore = client.TestSentRequests;
        client.TestTickRequests(0.2f, previous + 0.2f);
        client.TestTickRequests(10f, previous + 10f);
        Check("i911-real-host-outcome-stops-all-later-request-sends", client.TestSentRequests == sentBefore
            && client.TestPendingCount == 0);
        Diag("i911-terminal tick=" + Time.unscaledTime + " count=" + client.TestSentRequests
            + " lastSend=" + client.TestSentRequestTime(client.TestSentRequests - 1));
    }

    private static void DisconnectAndNonClientTicksRetireSubmittedRequests()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        Time.unscaledTime = 0f;
        uint ordinal = client.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(450), 7,
            new Vector2(12f, 10f));
        client.TestTickRequests(6.1f, 6.1f);
        client.TestDisconnect();
        client.TestTickRequests(1f, 7.1f);
        Check("i911-disconnect-uses-the-real-send-removal-path", ordinal == 1
            && client.TestPendingCount == 0 && client.TestSentRequests == 1
            && client.TestInvalid == 1 && client.TestHasLog("dropped: no host connection"));
        client.TestTickRequests(3f, 10.1f);
        Check("i911-disconnected-request-never-sends-again", client.TestPendingCount == 0
            && client.TestSentRequests == 1);
        Diag("i911-disconnect tick=" + Time.unscaledTime + " count=" + client.TestSentRequests
            + " lastSend=" + client.TestSentRequestTime(client.TestSentRequests - 1));
        client.TestConfigureClient(2);

        EtgMultiplayer.EtgMultiplayerPlugin changedRole = NewClient(2);
        AddTeleporter();
        Time.unscaledTime = 0f;
        uint changedOrdinal = changedRole.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(450), 7,
            new Vector2(12f, 10f));
        changedRole.TestTickRequests(6.1f, 6.1f);
        changedRole.TestConfigureHost(2, "91100002-2222-2222-2222-222222222222");
        changedRole.TestTickRequests(1f, 7.1f);
        Check("i911-non-client-tick-clears-the-real-submitted-pending", changedOrdinal == 1
            && changedRole.TestPendingCount == 0 && changedRole.TestSentRequests == 1
            && changedRole.TestInvalid == 0);
        changedRole.TestTickRequests(3f, 10.1f);
        Check("i911-non-client-request-never-sends-again", changedRole.TestPendingCount == 0
            && changedRole.TestSentRequests == 1);
        Diag("i911-role tick=" + Time.unscaledTime + " count=" + changedRole.TestSentRequests
            + " lastSend=" + changedRole.TestSentRequestTime(changedRole.TestSentRequests - 1));
    }

    private static void NukeSubmissionsRecoverTransportHoles(int refusals, string scenario)
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "91400001-1111-1111-1111-111111111111");
        host.TestCoopPosition(2, 10f, 10f);
        TargetedAttackPlayerItem nuke = (TargetedAttackPlayerItem)PickupObjectDatabase.GetById(443);
        Time.unscaledTime = 0f;
        int explosionsBefore = Exploder.explosions;
        int circlesBefore = DeadlyDeadlyGoopManager.totalCircles;
        client.TestRefuseNextRequests(refusals);
        uint strikeOrdinal = client.TestSubmit(nuke, 1, new Vector2(12f, 10f));
        uint goopOrdinal = client.TestSubmit(nuke, 2, new Vector2(12f, 10f));
        byte[] strikeRequest = client.TestSentRequestPacket(0);
        byte[] goopRequest = client.TestSentRequestPacket(1);
        Check(scenario + "-same-443-submits-both-profiles-without-waiting", strikeOrdinal == 1
            && goopOrdinal == 2 && nuke.doesStrike && nuke.doesGoop
            && nuke.strikeExplosionData.damage == 200f && nuke.goopRadius == 8f
            && client.TestSentRequests == 2 && client.TestPendingCount == 2
            && strikeRequest != null && goopRequest != null
            && BitConverter.ToInt32(strikeRequest, 8) == 443 && strikeRequest[24] == 1
            && BitConverter.ToInt32(goopRequest, 8) == 443 && goopRequest[24] == 2
            && client.TestSentRequestTime(0) == 0f && client.TestSentRequestTime(1) == 0f);
        Check(scenario + "-fixture-transport-refuses-the-requested-first-sends",
            client.TestRequestSendResult(0) == EtgMultiplayer.SendResult.WouldBlock
            && client.TestRequestSendResult(1) == (refusals == 2
                ? EtgMultiplayer.SendResult.WouldBlock : EtgMultiplayer.SendResult.Sent)
            && client.TestAdmittedRequests == 2 - refusals && host.TestExecutedCount == 0);
        if (refusals == 2)
        {
            client.TestTickRequests(0.16f, 0.16f);
            Check(scenario + "-real-tick-retries-goop-before-strike", client.TestSentRequests == 4
                && client.TestAdmittedRequests == 2
                && SameBytes(goopRequest, client.TestAdmittedRequest(0))
                && SameBytes(strikeRequest, client.TestAdmittedRequest(1)));
        }
        int goopAnswerIndex = host.TestBroadcastAnswers;
        int goopAnswers = host.TestHostRequest(client.TestAdmittedRequest(0));
        byte[] goopAnswer = host.TestAnswerAt(goopAnswerIndex);
        if (goopAnswer != null) client.TestReceive(goopAnswer);
        host.TestHostRequest(client.TestSentReceiptPacket(0));
        Check(scenario + "-later-goop-has-a-real-executed-result", goopAnswers == 1
            && goopAnswer != null && goopAnswer[5] == 1 && goopAnswer[24] == 2
            && BitConverter.ToUInt32(goopAnswer, 12) == goopOrdinal
            && host.TestWatermark(2) == goopOrdinal && host.TestGoopAccepted == 1
            && DeadlyDeadlyGoopManager.totalCircles == circlesBefore + 1
            && DeadlyDeadlyGoopManager.lastRadius == 8f && host.TestConfirmed == 1
            && client.TestPendingCount == 1 && client.TestHasPending(strikeOrdinal));
        if (refusals == 1)
        {
            Check(scenario + "-later-first-send-completes-before-any-retry-tick",
                client.TestSentRequests == 2 && Time.unscaledTime == 0f);
            client.TestTickRequests(0.16f, 0.16f);
            Check(scenario + "-real-tick-retries-only-the-refused-strike", client.TestSentRequests == 3
                && client.TestAdmittedRequests == 2
                && SameBytes(strikeRequest, client.TestAdmittedRequest(1)));
        }
        int strikeAnswerIndex = host.TestBroadcastAnswers;
        int strikeAnswers = host.TestHostRequest(client.TestAdmittedRequest(1));
        byte[] strikeAnswer = host.TestAnswerAt(strikeAnswerIndex);
        Check(scenario + "-hole-executes", strikeAnswers == 1 && strikeAnswer != null
            && strikeAnswer[5] == 1 && strikeAnswer[6] == 0 && strikeAnswer[24] == 1
            && BitConverter.ToInt32(strikeAnswer, 8) == 443
            && BitConverter.ToUInt32(strikeAnswer, 12) == strikeOrdinal
            && host.TestStrikeAccepted == 1 && host.TestGoopAccepted == 1
            && host.TestExecutedCount == 2 && Exploder.explosions == explosionsBefore + 1
            && Exploder.lastData == nuke.strikeExplosionData && Exploder.lastData.damage == 200f
            && host.TestWatermark(2) == goopOrdinal);
        if (strikeAnswer != null) client.TestReceive(strikeAnswer);
        host.TestHostRequest(client.TestSentReceiptPacket(1));
        Check(scenario + "-pending-converges", client.TestPendingCount == 0
            && client.TestSentReceipts == 2 && client.TestPresentationPlayed == 1
            && host.TestConfirmed == 2 && host.TestUnknown == 0 && host.TestDeferred == 0);
        int sendsBefore = client.TestSentRequests;
        client.TestTickRequests(2f, 2.16f);
        Check(scenario + "-settled-results-stop-retries", client.TestPendingCount == 0
            && client.TestSentRequests == sendsBefore);
        host.TestHostRequest(strikeRequest);
        host.TestHostRequest(goopRequest);
        Check(scenario + "-duplicates-do-not-repeat-native-boundaries", host.TestExecutedCount == 2
            && Exploder.explosions == explosionsBefore + 1
            && DeadlyDeadlyGoopManager.totalCircles == circlesBefore + 1);
        Diag(scenario + " native=fixture transport=fixture highest=" + host.TestWatermark(2)
            + " executed=" + host.TestExecutedCount + " pending=" + client.TestPendingCount);
    }

    private static void DeferredHoleRecoversAfterALaterAdmission()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        AddTeleporter();
        SetupEscapeFloor(100, 200);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "91400002-2222-2222-2222-222222222222");
        host.TestCoopPosition(2, 10f, 10f);
        bool filled = true;
        for (int activation = 1; activation <= 32; activation++)
        {
            Time.unscaledTime = activation * 0.5f;
            uint ordinal = client.TestSubmit((PlayerItem)PickupObjectDatabase.GetById(450), 7,
                new Vector2(12f, 10f));
            int answerIndex = host.TestBroadcastAnswers;
            host.TestHostRequest(client.TestAdmittedRequest(activation - 1));
            byte[] answer = host.TestAnswerAt(answerIndex);
            if (answer != null) client.TestReceive(answer);
            filled &= ordinal == (uint)activation && answer != null && answer[5] == 1
                && client.TestPendingCount == 0;
        }
        Check("i914-deferred-fills-real-unconfirmed-capacity", filled && host.TestAnswerCacheSize == 32
            && host.TestExecutedCount == 32 && host.TestConfirmed == 0 && client.TestSentReceipts == 32);
        Time.unscaledTime = 17f;
        TargetedAttackPlayerItem nuke = (TargetedAttackPlayerItem)PickupObjectDatabase.GetById(443);
        uint strikeOrdinal = client.TestSubmit(nuke, 1, new Vector2(12f, 10f));
        byte[] strikeRequest = client.TestAdmittedRequest(32);
        host.TestHostRequest(strikeRequest);
        byte[] deferred = host.TestAnswerAt(host.TestBroadcastAnswers - 1);
        if (deferred != null) client.TestReceive(deferred);
        Check("i914-deferred-is-real-capacity-backpressure", strikeOrdinal == 33 && deferred != null
            && deferred[5] == 0 && deferred[6] == 6 && BitConverter.ToUInt32(deferred, 12) == 33
            && host.TestDeferred == 1 && host.TestWatermark(2) == 32 && host.TestExecutedCount == 32
            && client.TestPendingCount == 1 && client.TestDeferredAnswers == 1
            && client.TestSentReceipts == 32);
        host.TestHostRequest(client.TestSentReceiptPacket(0));
        host.TestHostRequest(client.TestSentReceiptPacket(1));
        uint goopOrdinal = client.TestSubmit(nuke, 2, new Vector2(12f, 10f));
        int goopAnswerIndex = host.TestBroadcastAnswers;
        host.TestHostRequest(client.TestAdmittedRequest(33));
        byte[] goopAnswer = host.TestAnswerAt(goopAnswerIndex);
        if (goopAnswer != null) client.TestReceive(goopAnswer);
        host.TestHostRequest(client.TestSentReceiptPacket(32));
        Check("i914-deferred-later-first-send-admits-after-real-receipts", goopOrdinal == 34
            && goopAnswer != null && goopAnswer[5] == 1 && goopAnswer[24] == 2
            && host.TestExecutedCount == 33 && host.TestWatermark(2) == 34
            && host.TestConfirmed == 3 && host.TestAnswerEvicted == 1
            && client.TestPendingCount == 1 && client.TestHasPending(strikeOrdinal));
        client.TestTickRequests(0.16f, 17.16f);
        byte[] retry = client.TestAdmittedRequest(34);
        int strikeAnswerIndex = host.TestBroadcastAnswers;
        int answers = host.TestHostRequest(retry);
        byte[] strikeAnswer = host.TestAnswerAt(strikeAnswerIndex);
        Check("i914-deferred-hole-executes", SameBytes(strikeRequest, retry) && answers == 1
            && strikeAnswer != null && strikeAnswer[5] == 1 && strikeAnswer[24] == 1
            && BitConverter.ToUInt32(strikeAnswer, 12) == strikeOrdinal
            && host.TestExecutedCount == 34 && host.TestStrikeAccepted == 1
            && host.TestGoopAccepted == 1 && host.TestWatermark(2) == 34 && host.TestAnswerEvicted == 2);
        if (strikeAnswer != null) client.TestReceive(strikeAnswer);
        host.TestHostRequest(client.TestSentReceiptPacket(33));
        Check("i914-deferred-pending-converges", client.TestPendingCount == 0
            && client.TestSentReceipts == 34 && host.TestConfirmed == 4 && host.TestDeferred == 1);
        int sendsBefore = client.TestSentRequests;
        client.TestTickRequests(2f, 19.16f);
        Check("i914-deferred-terminal-result-stops-retries", client.TestPendingCount == 0
            && client.TestSentRequests == sendsBefore);
    }

    private static void RetirementWindowDistinguishesAge63From64()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "91400003-3333-3333-3333-333333333333");
        host.TestCoopPosition(2, 10f, 10f);
        TargetedAttackPlayerItem nuke = (TargetedAttackPlayerItem)PickupObjectDatabase.GetById(443);
        Time.unscaledTime = 0f;
        for (int activation = 1; activation <= 66; activation++)
            client.TestSubmit(nuke, activation == 66 ? (byte)2 : (byte)1, new Vector2(12f, 10f));
        host.TestHostRequest(client.TestAdmittedRequest(65));
        Check("i914-boundary-later-66-retires-with-65-unseen-holes", host.TestWatermark(2) == 66
            && host.TestExecutedCount == 1 && host.TestAnswerCacheSize == 1 && client.TestPendingCount == 66);
        Time.unscaledTime = 0.5f;
        int age63Index = host.TestBroadcastAnswers;
        int age63Answers = host.TestHostRequest(client.TestAdmittedRequest(2));
        byte[] age63 = host.TestAnswerAt(age63Index);
        Check("i914-age63-hole-executes", age63Answers == 1 && age63 != null && age63[5] == 1
            && BitConverter.ToUInt32(age63, 12) == 3 && host.TestExecutedCount == 2
            && host.TestWatermark(2) == 66 && host.TestUnprovenReplay == 0);
        Time.unscaledTime = 1f;
        int answersBefore = host.TestBroadcastAnswers;
        long executionsBefore = host.TestExecutedCount;
        long unprovenBefore = host.TestUnprovenReplay;
        int age64Answers = host.TestHostRequest(client.TestAdmittedRequest(1));
        Check("i914-age64-hole-stays-unanswered-and-unexecuted", age64Answers == 0
            && host.TestBroadcastAnswers == answersBefore && host.TestExecutedCount == executionsBefore
            && host.TestUnprovenReplay == unprovenBefore + 1 && !AnswerExistsFor(host, 2));
        int age65Answers = host.TestHostRequest(client.TestAdmittedRequest(0));
        Check("i914-age65-hole-cannot-alias-an-unretired-bit", age65Answers == 0
            && host.TestBroadcastAnswers == answersBefore && host.TestExecutedCount == executionsBefore
            && host.TestUnprovenReplay == unprovenBefore + 2 && !AnswerExistsFor(host, 1));
        if (age63 != null) client.TestReceive(age63);
        Check("i914-age64-pending-is-not-falsely-retired", client.TestHasPending(2));
    }

    private static void ReclaimedRetiredBitsSurviveNearbyHoles()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "91400004-4444-4444-4444-444444444444");
        host.TestCoopPosition(2, 10f, 10f);
        TargetedAttackPlayerItem nuke = (TargetedAttackPlayerItem)PickupObjectDatabase.GetById(443);
        bool settled = true;
        for (int activation = 1; activation <= 35; activation++)
        {
            Time.unscaledTime = activation * 0.5f;
            client.TestSubmit(nuke, 1, new Vector2(activation == 2 ? 100f : 12f, 10f));
            if (activation == 3) continue;
            int answerIndex = host.TestBroadcastAnswers;
            host.TestHostRequest(client.TestAdmittedRequest(activation - 1));
            byte[] answer = host.TestAnswerAt(answerIndex);
            if (answer != null) client.TestReceive(answer);
            host.TestHostRequest(client.TestSentReceiptPacket((int)client.TestSentReceipts - 1));
            settled &= answer != null && answer[5] == (activation == 2 ? 0 : 1);
        }
        Check("i914-reclaim-real-receipts-retire-success-and-rejection", settled
            && host.TestConfirmed == 34 && host.TestAnswerEvicted == 2 && host.TestAnswerCacheSize == 32
            && host.TestExecutedCount == 33 && host.TestWatermark(2) == 35
            && client.TestPendingCount == 1 && client.TestHasPending(3));
        Time.unscaledTime = 20f;
        int answersBefore = host.TestBroadcastAnswers;
        long executionsBefore = host.TestExecutedCount;
        int explosionsBefore = Exploder.explosions;
        int successReplay = host.TestHostRequest(client.TestAdmittedRequest(0));
        host.TestCoopPosition(2, 100f, 10f);
        int rejectionReplay = host.TestHostRequest(client.TestAdmittedRequest(1));
        Check("i914-reclaimed-retired-bits-prevent-second-execution", successReplay == 0 && rejectionReplay == 0
            && host.TestExecutedCount == executionsBefore && host.TestBroadcastAnswers == answersBefore
            && Exploder.explosions == explosionsBefore && host.TestUnprovenReplay == 2);
        host.TestCoopPosition(2, 10f, 10f);
        int holeIndex = host.TestBroadcastAnswers;
        host.TestHostRequest(client.TestAdmittedRequest(2));
        byte[] hole = host.TestAnswerAt(holeIndex);
        Check("i914-reclaimed-neighbor-hole-still-executes", hole != null && hole[5] == 1
            && BitConverter.ToUInt32(hole, 12) == 3 && host.TestExecutedCount == executionsBefore + 1
            && host.TestWatermark(2) == 35);
        if (hole != null) client.TestReceive(hole);
        host.TestHostRequest(client.TestSentReceiptPacket((int)client.TestSentReceipts - 1));
        Check("i914-reclaimed-hole-pending-converges", client.TestPendingCount == 0 && host.TestConfirmed == 35);
    }

    private static void ExistingAnswerReplaysOutsideTheWindow()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "91400005-5555-5555-5555-555555555555");
        host.TestCoopPosition(2, 10f, 10f);
        TargetedAttackPlayerItem nuke = (TargetedAttackPlayerItem)PickupObjectDatabase.GetById(443);
        Time.unscaledTime = 0f;
        client.TestSubmit(nuke, 1, new Vector2(12f, 10f));
        byte[] firstRequest = client.TestAdmittedRequest(0);
        host.TestHostRequest(firstRequest);
        byte[] recorded = host.TestAnswerAt(0);
        for (int activation = 2; activation <= 66; activation++)
            client.TestSubmit(nuke, 2, new Vector2(12f, 10f));
        host.TestHostRequest(client.TestAdmittedRequest(65));
        int replayIndex = host.TestBroadcastAnswers;
        int replays = host.TestHostRequest(firstRequest);
        byte[] replay = host.TestAnswerAt(replayIndex);
        Check("i914-existing-answer-replays-outside-64-window", host.TestWatermark(2) == 66
            && replays == 1 && SameBytes(recorded, replay) && host.TestReplays == 1
            && host.TestExecutedCount == 2 && host.TestUnprovenReplay == 0);
        if (replay != null) client.TestReceive(replay);
        host.TestHostRequest(client.TestSentReceiptPacket(0));
        Check("i914-outside-window-recorded-result-retires-its-pending", !client.TestHasPending(1)
            && client.TestPendingCount == 65 && host.TestConfirmed == 1);
    }

    private static void IdentityAndFloorResetRetirementState()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "91400006-6666-6666-6666-666666666666");
        host.TestCoopPosition(2, 10f, 10f);
        TargetedAttackPlayerItem nuke = (TargetedAttackPlayerItem)PickupObjectDatabase.GetById(443);
        Time.unscaledTime = 0f;
        client.TestSubmit(nuke, 1, new Vector2(12f, 10f));
        host.TestHostRequest(client.TestAdmittedRequest(0));
        host.TestRebindHostSlot("91400007-7777-7777-7777-777777777777");
        host.TestRefreshHostBinding();
        Check("i914-rebind-clears-both-retirement-dictionaries", host.TestWatermarkSlots == 0
            && host.TestRetiredSlots == 0 && host.TestAnswerCacheSize == 0 && host.TestSlotRebinds == 1);
        EtgMultiplayer.EtgMultiplayerPlugin rebound = new EtgMultiplayer.EtgMultiplayerPlugin();
        rebound.TestConfigureClient(2);
        Time.unscaledTime = 1f;
        rebound.TestSubmit(nuke, 2, new Vector2(12f, 10f));
        rebound.TestSubmit(nuke, 1, new Vector2(12f, 10f));
        host.TestHostRequest(rebound.TestAdmittedRequest(1));
        int earlierIndex = host.TestBroadcastAnswers;
        host.TestHostRequest(rebound.TestAdmittedRequest(0));
        byte[] earlier = host.TestAnswerAt(earlierIndex);
        Check("i914-rebind-clears-the-previous-owners-retired-bit", earlier != null && earlier[5] == 1
            && earlier[24] == 2 && BitConverter.ToUInt32(earlier, 12) == 1
            && host.TestExecutedCount == 3 && host.TestWatermark(2) == 2
            && host.TestAnswerCacheSize == 2 && host.TestSlotRebinds == 1);
        host.TestClearAnswerRecord();
        rebound.TestClearAnswerRecord();
        Check("i914-floor-real-reset-clears-both-retirement-dictionaries", host.TestWatermarkSlots == 0
            && host.TestRetiredSlots == 0 && host.TestAnswerCacheSize == 0 && rebound.TestPendingCount == 0);
        uint freshOrdinal = rebound.TestSubmit(nuke, 2, new Vector2(12f, 10f));
        int freshIndex = host.TestBroadcastAnswers;
        host.TestHostRequest(rebound.TestAdmittedRequest(2));
        byte[] fresh = host.TestAnswerAt(freshIndex);
        if (fresh != null) rebound.TestReceive(fresh);
        host.TestHostRequest(rebound.TestSentReceiptPacket(0));
        Check("i914-floor-next-ordinal-completes-after-real-reset", freshOrdinal == 3
            && fresh != null && fresh[5] == 1 && fresh[24] == 2 && host.TestWatermark(2) == 3
            && rebound.TestPendingCount == 0 && host.TestConfirmed == 1);
    }

    private static void ShieldAuthorityWindowUsesScaledClock()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = NewClient(2);
        ActiveShieldItem shield = new ActiveShieldItem { PickupObjectId = 447 };
        PickupObjectDatabase.Items[447] = shield;
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.TestConfigureHost(2, "15900000-1111-1111-1111-111111111111");
        host.TestCoopPosition(2, 10f, 10f);
        Time.unscaledTime = 20f;
        BraveTime.ScaledTimeSinceStartup = 100f;
        client.TestQueuePendingViaRealSend(447, 1, 5, 10f, 10f);
        byte[] request = client.TestLastRequestBytes;
        Check("i1590-authority-shield-deadline-uses-scaled-not-wall-clock",
            host.TestHostRequest(request) == 1 && host.TestExecutedCount == 1
            && host.TestShieldUntil(2) == 105f);
        Time.unscaledTime = 1000f;
        Check("i1590-paused-shield-answer-replay-does-not-rebase-deadline",
            host.TestHostRequest(request) == 1 && host.TestExecutedCount == 1
            && host.TestShieldUntil(2) == 105f);
        BraveTime.ScaledTimeSinceStartup = 102f;
        client.TestQueuePendingViaRealSend(447, 2, 5, 10f, 10f);
        Check("i1590-next-shield-use-starts-from-current-scaled-clock",
            host.TestHostRequest(client.TestLastRequestBytes) == 1 && host.TestExecutedCount == 2
            && host.TestShieldUntil(2) == 107f);
    }

    public static int Main(string[] args)
    {
        try
        {
            Console.WriteLine("ACTIVE_ITEM_AUTHORITY_START");
            Console.Out.Flush();            OtherSlotAnswerMustNotClearThisPending();
            OtherItemAnswerMustNotClearThisPending();
            OwnSlotAnswerClearsThisPendingExactlyOnce();
            HealStillAppliesOncePerActivationOnEveryProcess();
            OwnSlotHealAppliesForItsOwnActivation();
            RejectedAnswerAlsoBelongsToItsOwner();
            EscapeProfilesKeepTheirOwnAnswerSemantics();
            PrototypeReceiptsFollowTheSameMovement();
#if ACTIVE_ITEM_TELEFRAG
            PrototypeTelefragAfterLanding();
#endif
            RealSendIsRetransmittedWhenTheRequestIsLost();
            ForeignAnswerThenTheRealTickStillRetransmits();
            RepeatedAndGlobalHealAnswersAreNotWronglyLimited();
            OutOfRangeHealOwnersLeaveTheSameRequestPending();
            OrdinalReservationPreservesFirstSendAndRetryOrder();
            AuthorityAnswersCarryTheAppliedResultAndReplayVerbatim();
            UnrecordedAndFailedOutcomesAreNeverAnnouncedAsExecuted();
            TheAnswerRecordIsBoundedAndBoundToTheConnection();
            ResultsAreAdmittedConfirmedAndNeverLost();
            OrdinaryRejectionsReleaseCapacityForTheNextLegalUse();
            ReclaimedRejectionsRemainTerminalWhenTheOwnerMovesIntoRange();
            LostAndLateRejectionReceiptsConvergeWithoutEffects();
            BusyRejectionsAndDeferredAnswersKeepDistinctReceiptSemantics();
            ALostReceiptIsConfirmedAgainWithoutApplyingTwice();
            ASharedConsumerRefusalIsRecoveredExactlyOnce();
            ATerminalUnknownIsConfirmedAndMismatchedReceiptsAreRejected();
            TheHostTickRecoversARefusedConsumer();
            AConsumerIsRetiredOnlyByAProvableRebind();
            UnappliableResultsWaitAndDeferralsDoNotExpire();
            SharedPresentationConsumersReceiveTheResultExactlyOnce();
            StaleIdentityDeliveriesAndConfirmationsAreRefused();
            ASeatIsRetiredOnlyByAProvableDeparture();
            UnresolvedRequestsKeepRetryingInsteadOfExpiring();
            LocalOutcomesGateTheirOwnConfirmation();
            TheRopeResultCarriesItsResolvedDestinationAndReplaysVerbatim();
            TheAuthorityOnlyAnnouncesWhatItApplied();
            SubmittedRequestsStartOnTheFastCadence();
            AttemptBudgetKeepsEverySubsequentRetrySlow();
            TimeBudgetKeepsEverySubsequentRetrySlow();
            HostDeferredRestoresFastRetriesAndARealOutcomeEndsThem();
            DisconnectAndNonClientTicksRetireSubmittedRequests();
            NukeSubmissionsRecoverTransportHoles(2, "i914-double-refusal");
            NukeSubmissionsRecoverTransportHoles(1, "i914-single-refusal");
            DeferredHoleRecoversAfterALaterAdmission();
            RetirementWindowDistinguishesAge63From64();
            ReclaimedRetiredBitsSurviveNearbyHoles();
            ExistingAnswerReplaysOutsideTheWindow();
            IdentityAndFloorResetRetirementState();
            ShieldAuthorityWindowUsesScaledClock();
            RejectedReplacedActiveItemRestoresCooldownAndUses();
            DeferredAndIndeterminateDoNotRollbackActiveItem();
            RejectedAdditiveActiveItemDoesNotRollback();
            MultiProfileSingleUseRollbackRequiresAllProfilesRejected();
        }
        catch (Exception exception)
        {
            Console.WriteLine("CRASH " + exception.GetType().FullName + ": " + exception.Message);
            Console.Out.Flush();
            return 2;
        }
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
            + " nativeUnityExecution=false realAnswerDatagram=true"
            + (failedNames.Count == 0 ? "" : " failed=" + string.Join(",", failedNames.ToArray())));
        Console.Out.Flush();
        return failures == 0 ? 0 : 1;
    }

    private static void RejectedReplacedActiveItemRestoresCooldownAndUses()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = new EtgMultiplayer.EtgMultiplayerPlugin();
        client.TestConfigureClient(1);
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = client;

        PlayerController player = new PlayerController();
        TargetedAttackPlayerItem item = new TargetedAttackPlayerItem { PickupObjectId = 443, numberOfUses = 2, CurrentRoomCooldown = 0, CurrentDamageCooldown = 0f, consumable = false };
        player.activeItems.Add(item);
        GameManager.Instance = new GameManager { PrimaryPlayer = player };
        PickupObjectDatabase.Items[443] = item;

        uint ordinal = client.TestSubmit(item, 1, new Vector2(3f, 4f), true);
        item.numberOfUses = 1;
        item.CurrentRoomCooldown = 3;
        item.CurrentDamageCooldown = 150f;
        EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemUsePostfix(item, false);

        byte[] reject = client.TestBuildAnswer(1, 443, ordinal, 1, new Vector2(3f, 4f), 0, 2);
        client.TestReceive(reject);

        Check("b2-rollback-uses-restored", item.numberOfUses == 2);
        Check("b2-rollback-room-cd-restored", item.CurrentRoomCooldown == 0);
        Check("b2-rollback-dmg-cd-restored", item.CurrentDamageCooldown == 0f);

        TargetedAttackPlayerItem consumable = new TargetedAttackPlayerItem { PickupObjectId = 444, numberOfUses = 1, consumable = true };
        PickupObjectDatabase.Items[444] = consumable;
        player.activeItems.Clear();
        player.activeItems.Add(consumable);
        uint ordinal2 = client.TestSubmit(consumable, 1, new Vector2(3f, 4f), true);
        EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemUsePostfix(consumable, true);
        player.activeItems.Remove(consumable);

        byte[] reject2 = client.TestBuildAnswer(1, 444, ordinal2, 1, new Vector2(3f, 4f), 0, 2);
        client.TestReceive(reject2);
        Check("b2-rollback-consumable-readded", player.activeItems.Count == 1 && player.activeItems[0].PickupObjectId == 444);
    }

    private static void DeferredAndIndeterminateDoNotRollbackActiveItem()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = new EtgMultiplayer.EtgMultiplayerPlugin();
        client.TestConfigureClient(1);
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = client;

        PlayerController player = new PlayerController();
        TargetedAttackPlayerItem item = new TargetedAttackPlayerItem { PickupObjectId = 443, numberOfUses = 2, CurrentRoomCooldown = 0 };
        player.activeItems.Add(item);
        GameManager.Instance = new GameManager { PrimaryPlayer = player };

        uint ordinal = client.TestSubmit(item, 1, new Vector2(3f, 4f), true);
        item.numberOfUses = 1;
        item.CurrentRoomCooldown = 3;
        EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemUsePostfix(item, false);

        byte[] deferred = client.TestBuildAnswer(1, 443, ordinal, 1, new Vector2(3f, 4f), 0, 6);
        client.TestReceive(deferred);
        Check("b2-deferred-no-rollback", item.numberOfUses == 1 && item.CurrentRoomCooldown == 3);

        byte[] indeterminate = client.TestBuildAnswer(1, 443, ordinal, 1, new Vector2(3f, 4f), 0, 7);
        client.TestReceive(indeterminate);
        Check("b2-indeterminate-no-rollback", item.numberOfUses == 1 && item.CurrentRoomCooldown == 3);
    }

    private static void RejectedAdditiveActiveItemDoesNotRollback()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = new EtgMultiplayer.EtgMultiplayerPlugin();
        client.TestConfigureClient(1);
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = client;

        PlayerController player = new PlayerController();
        HealPlayerItem item = new HealPlayerItem { PickupObjectId = 109, numberOfUses = 2, CurrentRoomCooldown = 0 };
        player.activeItems.Add(item);
        GameManager.Instance = new GameManager { PrimaryPlayer = player };
        PickupObjectDatabase.Items[109] = item;

        uint ordinal = client.TestSubmit(item, 6, new Vector2(1f, 1f), false);
        item.numberOfUses = 1;
        item.CurrentRoomCooldown = 4;

        byte[] reject = client.TestBuildAnswer(1, 109, ordinal, 6, new Vector2(1f, 1f), 0, 2);
        client.TestReceive(reject);
        Check("b2-additive-no-rollback", item.numberOfUses == 1 && item.CurrentRoomCooldown == 4);
    }

    private static void MultiProfileSingleUseRollbackRequiresAllProfilesRejected()
    {
        EtgMultiplayer.EtgMultiplayerPlugin client = new EtgMultiplayer.EtgMultiplayerPlugin();
        client.TestConfigureClient(1);
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = client;

        PlayerController player = new PlayerController();
        TargetedAttackPlayerItem item = new TargetedAttackPlayerItem { PickupObjectId = 443, numberOfUses = 2, CurrentRoomCooldown = 0 };
        player.activeItems.Add(item);
        GameManager.Instance = new GameManager { PrimaryPlayer = player };
        PickupObjectDatabase.Items[443] = item;

        // Case 1: 2 profiles in one Use(), 1st executed, 2nd rejected -> NO rollback
        uint ord1 = client.TestSubmit(item, 1, new Vector2(3f, 4f), true);
        uint ord2 = client.TestSubmit(item, 1, new Vector2(3f, 4f), true);
        item.numberOfUses = 1;
        item.CurrentRoomCooldown = 3;
        EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemUsePostfix(item, false);

        client.TestReceive(client.TestBuildAnswer(1, 443, ord1, 1, new Vector2(3f, 4f), 1, 0));
        client.TestReceive(client.TestBuildAnswer(1, 443, ord2, 1, new Vector2(3f, 4f), 0, 2));
        Check("b2-multiprofile-partial-exec-no-rollback", item.numberOfUses == 1 && item.CurrentRoomCooldown == 3);

        // Case 2: 2 profiles in one Use(), both rejected -> rollback only after 2nd rejection
        item.numberOfUses = 2;
        item.CurrentRoomCooldown = 0;
        uint ord3 = client.TestSubmit(item, 1, new Vector2(3f, 4f), true);
        uint ord4 = client.TestSubmit(item, 1, new Vector2(3f, 4f), true);
        item.numberOfUses = 1;
        item.CurrentRoomCooldown = 3;
        EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemUsePostfix(item, false);

        client.TestReceive(client.TestBuildAnswer(1, 443, ord3, 1, new Vector2(3f, 4f), 0, 2));
        Check("b2-multiprofile-wait-all-before-rollback", item.numberOfUses == 1 && item.CurrentRoomCooldown == 3);
        client.TestReceive(client.TestBuildAnswer(1, 443, ord4, 1, new Vector2(3f, 4f), 0, 2));
        Check("b2-multiprofile-all-rejected-rolls-back", item.numberOfUses == 2 && item.CurrentRoomCooldown == 0);
    }
}
