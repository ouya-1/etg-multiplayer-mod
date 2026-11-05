using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return value != null; }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 left, Vector2 right)
        { return new Vector2(left.x - right.x, left.y - right.y); }
    }

    public class GameObject : Object
    {
        public bool activeSelf = true;
        public object component;
        public void SetActive(bool active) { activeSelf = active; }
        public T GetComponent<T>() where T : class { return component as T; }
    }

    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }

    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int Min(int left, int right) { return Math.Min(left, right); } }
}

namespace Dungeonator
{
    public sealed class RoomHandler { public bool IsSealed; }
    public sealed class Dungeon { }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, Flags); }
        public static MethodInfo Method(Type type, string name, Type[] parameters = null)
        { return parameters == null ? type.GetMethod(name, Flags) : type.GetMethod(name, Flags, null, parameters, null); }
        public static MethodInfo PropertyGetter(Type type, string name) { return type.GetProperty(name, Flags).GetGetMethod(true); }
        public static MethodInfo PropertySetter(Type type, string name) { return type.GetProperty(name, Flags).GetSetMethod(true); }
    }

    public sealed class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public sealed class Harmony
    {
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod transpiler = null) { }
    }

    public sealed class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public List<Label> labels = new List<Label>();
        public List<object> blocks = new List<object>();
        public CodeInstruction(OpCode code, object value = null) { opcode = code; operand = value; }
    }
}

namespace HutongGames.PlayMaker.Actions
{
    public static class EndConversation
    {
        public static void ForceEndConversation(TalkDoerLite keeper) { keeper.IsTalking = false; }
    }
}

public static class AkSoundEngine
{
    public static void PostEvent(string name, GameObject source) { }
}
public static class StringTableManager
{
    public static string GetEnemiesString(string key) { return "Bello"; }
}

public enum ColliderType { HitBox }
public sealed class SpeculativeRigidbody : Component
{
    public Vector2 Position, Velocity;
    public bool enabled = true;
    public Vector2 GetUnitCenter(ColliderType collider) { return Position; }
}
public sealed class HealthHaver { public bool IsAlive = true; }
public sealed class Gun { public bool IsFiring; }
public sealed class PlayerController : Component
{
    public enum EscapeSealedRoomStyle { TELEPORTER }
    public bool IsFiring, IsGhost, IsStealthed, ForceRefreshInteractable;
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public RoomHandler CurrentRoom;
    public Gun CurrentGun = new Gun();
    public int Escapes;
    public void Update() { }
    public void EscapeRoom(EscapeSealedRoomStyle style, bool resetRoom) { Escapes++; }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer, BestActivePlayer;
    public PlayerController[] AllPlayers;
}
public sealed class tk2dSpriteAnimationClip
{
    public string name;
    public object[] frames = new object[8];
}
public sealed class tk2dSpriteAnimator
{
    public bool enabled = true;
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame;
    public readonly Dictionary<string, tk2dSpriteAnimationClip> Clips = new Dictionary<string, tk2dSpriteAnimationClip>();
    public tk2dSpriteAnimationClip GetClipByName(string name)
    { tk2dSpriteAnimationClip clip; Clips.TryGetValue(name, out clip); return clip; }
    public bool EventsSkipped;
    public void Play(tk2dSpriteAnimationClip clip, float start, float rate, bool skipEvents)
    { CurrentClip = clip; EventsSkipped = skipEvents; }
    public void SetFrame(int frame, bool triggerEvents) { CurrentFrame = frame; }
}
public sealed class AIAnimator
{
    public bool enabled = true;
    public float FacingDirection;
}
public sealed class BehaviorSpeculator
{
    public bool enabled;
    public int Interrupts;
    public SpeculativeRigidbody TargetRigidbody { get { return null; } }
    public Vector2 TargetVelocity { get { return Vector2.zero; } }
    public void InterruptAndDisable() { enabled = false; Interrupts++; }
}
public sealed class Projectile : Component { public string OwnerName; }
public sealed class AIBulletBank : Component
{
    public sealed class Entry { public GameObject BulletObject; }
    public object gameActor;
    public SpeculativeRigidbody FixedPlayerRigidbody;
    public readonly List<Entry> Bullets = new List<Entry>();
    public Entry GetBullet(string name) { return Bullets.Count == 0 ? null : Bullets[0]; }
    public GameObject CreateProjectileFromBank(Vector2 position, float angle, string name, string spawnTransform,
        bool first, bool second, bool third)
    { return new GameObject(); }
}
public sealed class TalkDoerLite : Component
{
    public bool IsInteractable = true, IsTalking;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public AIBulletBank bulletBank = new AIBulletBank();
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public AIAnimator aiAnimator = new AIAnimator();
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
}
public sealed class TestShopFsm
{
    public bool enabled = true;
    public readonly List<string> Events = new List<string>();
    public void SendEvent(string name) { Events.Add(name); }
}
public sealed class ShopItemController : Component
{
    public bool Acquired, Locked;
    public bool SetsFlagOnSteal;
    public GungeonFlags FlagToSetOnSteal;
    public int CurrentPrice = 10, Stocks;
    public int? OverridePrice;
    public void ForceOutOfStock() { Acquired = true; Stocks++; }
}
public enum GungeonFlags { TestUnlock }
public sealed class GameStatsManager
{
    public static readonly GameStatsManager Instance = new GameStatsManager();
    public int FlagSets;
    public void SetFlag(GungeonFlags flag, bool value) { FlagSets++; }
}
public sealed class BaseShopController : Component
{
    public enum AdditionalShopType { NONE, OTHER }
    private enum ShopState { Default, GunDrawn, Hostile, PreTeleportAway, TeleportAway, Gone, RefuseService }
    public AdditionalShopType baseShopType;
    public GameObject cat = new GameObject();
    public TestShopFsm shopkeepFSM = new TestShopFsm();
    private RoomHandler m_room;
    private TalkDoerLite m_shopkeep;
    private ShopState m_state;
    private int m_hitCount;
    private float m_timeSinceLastHit = 10f;
    private bool PreventTeleportingPlayerAway;
    private static bool s_emptyFutureShops;
    private readonly List<ShopItemController> m_itemControllers = new List<ShopItemController>();
    public int Id, GunEntries, HostileEntries, GoneEntries;
    public BaseShopController(int id, RoomHandler room)
    {
        Id = id;
        m_room = room;
        m_shopkeep = new TalkDoerLite();
        m_itemControllers.Add(new ShopItemController());
        foreach (string name in new string[] { "idle", "gun", "fire", "button", "hide" })
            m_shopkeep.spriteAnimator.Clips[name] = new tk2dSpriteAnimationClip { name = name };
        m_shopkeep.spriteAnimator.CurrentClip = m_shopkeep.spriteAnimator.Clips["idle"];
    }
    public RoomHandler Room { get { return m_room; } }
    public TalkDoerLite Keeper { get { return m_shopkeep; } }
    public List<ShopItemController> Items { get { return m_itemControllers; } }
    public int Hits { get { return m_hitCount; } }
    public int StateValue { get { return (int)m_state; } }
    public bool PreventTeleport { get { return PreventTeleportingPlayerAway; } }
    public void Advance(float delta) { m_timeSinceLastHit += delta; }
    public void Fire()
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.TestMayFire(this)) return;
        PlayerFired();
        EtgMultiplayer.EtgMultiplayerPlugin.TestPublished(this);
    }
    public void Transition(int state) { State = (ShopState)state; }
    public static bool Empty { get { return s_emptyFutureShops; } }
    private ShopState State
    {
        get { return m_state; }
        set { m_state = value; BeginState(value); EtgMultiplayer.EtgMultiplayerPlugin.TestPublished(this); }
    }
    private void Update() { }
    private void PlayerFired()
    {
        if (!(m_timeSinceLastHit > 2f)) return;
        m_hitCount++;
        m_timeSinceLastHit = 0f;
        if (m_state == ShopState.Default)
        {
            if (m_hitCount <= 1)
            {
                shopkeepFSM.SendEvent("betrayalWarning");
                EtgMultiplayer.EtgMultiplayerPlugin.TestPublished(this);
                return;
            }
            shopkeepFSM.SendEvent("betrayal");
            State = ShopState.GunDrawn;
        }
        else if (m_state == ShopState.GunDrawn) State = ShopState.Hostile;
        EtgMultiplayer.EtgMultiplayerPlugin.TestPublished(this);
    }
    private void LockItems() { foreach (ShopItemController item in m_itemControllers) item.Locked = true; }
    private void BeginState(ShopState state)
    {
        if (state == ShopState.GunDrawn)
        {
            GunEntries++;
            foreach (ShopItemController item in m_itemControllers) item.CurrentPrice *= 2;
        }
        else if (state == ShopState.Hostile)
        {
            HostileEntries++;
            shopkeepFSM.enabled = false;
            m_shopkeep.IsInteractable = false;
            m_shopkeep.behaviorSpeculator.enabled = true;
            LockItems();
            s_emptyFutureShops = true;
        }
        else if (state == ShopState.Gone)
        {
            GoneEntries++;
            cat.SetActive(false);
            shopkeepFSM.enabled = false;
            m_shopkeep.IsInteractable = false;
            m_shopkeep.behaviorSpeculator.InterruptAndDisable();
            m_shopkeep.specRigidbody.enabled = false;
            foreach (ShopItemController item in EtgMultiplayer.EtgMultiplayerPlugin.TestGoneItems(this)) item.ForceOutOfStock();
        }
        else if (state == ShopState.TeleportAway) m_shopkeep.behaviorSpeculator.InterruptAndDisable();
    }
}
public static class StaticReferenceManager
{
    public static readonly List<BaseShopController> AllShops = new List<BaseShopController>();
}

namespace EtgMultiplayer
{
    internal static class WireProtocol { public const uint Magic = 0x4D475445; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 163, TrapBulletKindBank = 0;
        private const int TrapOwnerFamily = 65535;
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, hosting = true;
        private byte mySlot = 1;
        private object manualPeer = new object();
        private sealed class Peer
        {
            public int assignedSlot;
            public bool remoteStealthed, Alive = true;
            public RoomHandler Room;
        }
        private sealed class NetworkProjectile { public int owner; public Projectile projectile; }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
        private readonly Dictionary<uint, Projectile> trapBulletTemplates = new Dictionary<uint, Projectile>();
        private readonly Dictionary<uint, byte> trapBulletKinds = new Dictionary<uint, byte>();
        private readonly List<byte[]> Sent = new List<byte[]>(), Broadcast = new List<byte[]>();
        private int Registered, RegisteredOwner;
        private ushort RegisteredTemplate;
        private byte RegisteredModule, RegisteredVariant;
        private static int EnvironmentId(byte kind, BaseShopController shop) { return shop.Id; }
        private static uint TrapBulletResourceHash(GameObject prefab) { return 0x12345678; }
        private static uint TrapBulletHash(NetworkProjectile state) { return 0x12345678; }
        private static bool IsTrapOwner(int owner) { return owner == TrapOwnerFamily; }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private bool IsRemoteTargetEligible(int slot, Peer peer) { return peer.Alive; }
        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.Alive ? peer.Room : null; }
        private void SendWorldPacket(byte[] packet, object peer) { Sent.Add(packet); }
        private bool BroadcastWorldPacket(byte[] packet) { Broadcast.Add(packet); return true; }
        private void RegisterHostProjectile(Projectile projectile, int owner, byte kind, ushort template, byte module, byte variant)
        { Registered++; RegisteredOwner = owner; RegisteredTemplate = template; RegisteredModule = module; RegisteredVariant = variant; }
        public static bool TestMayFire(BaseShopController shop) { return BelloPlayerFiredPrefix(shop); }
        public static void TestPublished(BaseShopController shop) { BelloPlayerFiredPostfix(shop); }
        public static List<ShopItemController> TestGoneItems(BaseShopController shop) { return BelloItemsForState(shop); }

        private static int checks, failures;
        private static void Check(bool passed, string name)
        {
            checks++;
            if (passed) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        private static EtgMultiplayerPlugin Start(bool client, params BaseShopController[] shops)
        {
            StaticReferenceManager.AllShops.Clear();
            StaticReferenceManager.AllShops.AddRange(shops);
            PlayerController local = new PlayerController { CurrentRoom = shops[0].Room };
            GameManager.Instance = new GameManager { PrimaryPlayer = local, BestActivePlayer = local,
                AllPlayers = new PlayerController[] { local } };
            Instance = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            Time.unscaledTime = 0f;
            return Instance;
        }

        private void Report(Peer peer, int shop, uint sequence, bool firing)
        {
            HandleBelloFiring(BelloReactionWire.WriteFiring(new BelloFiringFact {
                Slot = (byte)peer.assignedSlot, Shop = shop, Sequence = sequence, IsFiring = firing }, ProtocolRevision), peer);
        }

        private static BelloReactionFrame Latest(EtgMultiplayerPlugin plugin)
        {
            BelloReactionFrame frame;
            if (!BelloReactionWire.TryReadReaction(plugin.Broadcast[plugin.Broadcast.Count - 1], ProtocolRevision, out frame))
                throw new InvalidOperationException("Product could not decode its reaction");
            return frame;
        }

        public static int RunBelloCases()
        {
            RoomHandler room = new RoomHandler(), otherRoom = new RoomHandler();
            BaseShopController shop = new BaseShopController(11, room);
            EtgMultiplayerPlugin client = Start(true, shop);
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            local.CurrentGun.IsFiring = true;
            local.IsFiring = false;
            BelloPlayerUpdatePostfix(local);
            BelloFiringFact fact;
            Check(client.Sent.Count == 1 && BelloReactionWire.TryReadFiring(client.Sent[0], ProtocolRevision, out fact),
                "local alive presence emits a complete fact");
            BelloReactionWire.TryReadFiring(client.Sent[0], ProtocolRevision, out fact);
            Check(!fact.IsFiring && fact.Shop == 11, "Gun firing never substitutes Player IsFiring");
            local.IsFiring = true;
            BelloPlayerUpdatePostfix(local);
            BelloReactionWire.TryReadFiring(client.Sent[client.Sent.Count - 1], ProtocolRevision, out fact);
            Check(fact.IsFiring, "final native successful attack field is sampled");
            Time.unscaledTime += 0.11f;
            BelloPlayerUpdatePostfix(local);
            Check(client.Sent.Count == 3, "held ContinueAttack fact is refreshed without projectile events");
            local.IsFiring = false;
            BelloPlayerUpdatePostfix(local);
            BelloReactionWire.TryReadFiring(client.Sent[3], ProtocolRevision, out fact);
            Check(!fact.IsFiring, "final CeaseAttack result clears continuous firing");
            local.CurrentRoom = otherRoom;
            BelloPlayerUpdatePostfix(local);
            BelloReactionWire.TryReadFiring(client.Sent[4], ProtocolRevision, out fact);
            Check(fact.Shop == 0 && !fact.IsFiring, "normal room exit clears shop and firing");
            local.CurrentRoom = room;
            local.healthHaver.IsAlive = false;
            BelloPlayerUpdatePostfix(local);
            Check(client.Sent.Count == 5, "dead player does not become a living shop occupant");
            Check(!TestMayFire(shop), "client cannot drive a second native reaction chain");

            BaseShopController hostShop = new BaseShopController(21, room);
            BaseShopController untouched = new BaseShopController(22, otherRoom);
            EtgMultiplayerPlugin host = Start(false, hostShop, untouched);
            GameManager.Instance.PrimaryPlayer.CurrentRoom = otherRoom;
            Peer peer = new Peer { assignedSlot = 1, Room = room };
            host.remotePlayers[1] = peer;
            host.remoteTargetBodies[1] = new SpeculativeRigidbody { Position = new Vector2(3, 0), Velocity = new Vector2(2, 0) };
            host.Report(peer, 21, 1, true);
            Check(hostShop.Hits == 1 && hostShop.shopkeepFSM.Events.Count == 1, "only client in shop triggers native warning");
            Check(untouched.Hits == 0, "firing does not cross shop identity");
            BelloReactionFrame warning = Latest(host);
            hostShop.Advance(2f);
            host.Report(peer, 21, 2, true);
            Check(hostShop.Hits == 1, "native strict greater than two seconds is preserved");
            hostShop.Advance(0.01f);
            host.Report(peer, 21, 3, true);
            BelloReactionFrame gun = Latest(host);
            Check(hostShop.Hits == 2 && hostShop.StateValue == 1 && hostShop.Items[0].CurrentPrice == 20,
                "second qualified native fact draws gun and doubles price once");
            host.Report(peer, 21, 3, true);
            Check(hostShop.GunEntries == 1 && hostShop.Items[0].CurrentPrice == 20, "duplicate fact does not repeat gun draw");
            byte[] wrongSlot = BelloReactionWire.WriteFiring(new BelloFiringFact {
                Slot = 2, Shop = 21, Sequence = 10, IsFiring = true }, ProtocolRevision);
            hostShop.Advance(2.01f);
            host.HandleBelloFiring(wrongSlot, peer);
            Check(hostShop.Hits == 2, "wire slot cannot impersonate a different bound peer");
            host.Report(peer, 21, 4, true);
            BelloReactionFrame hostile = Latest(host);
            Check(hostShop.StateValue == 2 && hostShop.Items[0].Locked && hostShop.Keeper.behaviorSpeculator.enabled
                && BaseShopController.Empty, "third fact owns native hostile AI locks and future empty shops");
            host.TickBelloReactions();
            Check(BelloRemoteShopPresence(hostShop), "remote living in shop prevents premature Gone");
            SpeculativeRigidbody target = null;
            Check(!BelloTargetRigidbodyPrefix(hostShop.Keeper.behaviorSpeculator, ref target)
                && target == host.remoteTargetBodies[1], "native shop behavior uses existing remote target body");
            Vector2 velocity = Vector2.zero;
            Check(!BelloTargetVelocityPrefix(hostShop.Keeper.behaviorSpeculator, ref velocity) && velocity.x == 2f,
                "native attack lead uses the same target velocity");
            Check(hostShop.Keeper.bulletBank.FixedPlayerRigidbody == target, "native bullet script shares target identity");
            peer.Alive = false;
            Check(!BelloRemoteShopPresence(hostShop), "dead remote cannot keep hostile shop alive");
            peer.Alive = true;
            peer.Room = otherRoom;
            host.Report(peer, 0, 5, false);
            Check(!BelloRemoteShopPresence(hostShop), "all normal exits allow native Gone");
            hostShop.Transition(4);
            peer.Room = new RoomHandler { IsSealed = true };
            BelloShopUpdatePrefix(hostShop);
            Check(hostShop.PreventTeleport, "existing remote sealed room prevents native timeout teleport");
            hostShop.Transition(5);
            Check(Latest(host).TeleportCompleted && Latest(host).PreventTeleport,
                "native teleport-to-Gone outcome records its shared decision");

            BaseShopController replica = new BaseShopController(21, room);
            client = Start(true, replica);
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(warning, ProtocolRevision));
            client.TickBelloReactions();
            Check(replica.shopkeepFSM.Events.Count == 1 && replica.shopkeepFSM.Events[0] == "betrayalWarning",
                "warning retains native FSM event");
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(gun, ProtocolRevision));
            client.TickBelloReactions();
            Check(replica.GunEntries == 1 && replica.Items[0].CurrentPrice == 20 && replica.shopkeepFSM.Events[1] == "betrayal",
                "gun draw retains native FSM and host price result");
            gun.Sequence += 20;
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(gun, ProtocolRevision));
            client.TickBelloReactions();
            Check(replica.GunEntries == 1 && replica.Items[0].CurrentPrice == 20, "new snapshot never doubles twice");
            hostile.Sequence = gun.Sequence + 1;
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(hostile, ProtocolRevision));
            client.TickBelloReactions();
            Check(replica.StateValue == 2 && replica.HostileEntries == 0 && !replica.Keeper.behaviorSpeculator.enabled
                && replica.Items[0].Locked && !replica.shopkeepFSM.enabled, "hostile replica projects result without native AI setter");
            Check(!BelloShopUpdatePrefix(replica), "client does not run local hostile timeout or presence exit");
            hostile.Sequence++;
            hostile.Clip = "fire";
            hostile.AnimationFrame = 3;
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(hostile, ProtocolRevision));
            client.TickBelloReactions();
            Check(replica.Keeper.spriteAnimator.CurrentClip.name == "fire" && replica.Keeper.spriteAnimator.CurrentFrame == 3
                && !replica.Keeper.aiAnimator.enabled && !replica.Keeper.spriteAnimator.enabled
                && replica.Keeper.spriteAnimator.EventsSkipped,
                "host attack animation is applied without local behavior or gameplay animation callbacks");
            replica.Keeper.spriteAnimator.CurrentFrame = 4;
            client.TickBelloPresentation();
            Check(replica.Keeper.spriteAnimator.CurrentFrame == 3, "late presentation restores host frame without replaying gameplay events");
            BelloReactionFrame gone = new BelloReactionFrame { Shop = 21, Sequence = hostile.Sequence + 1,
                State = BelloShopState.Gone, HitCount = 3, EmptyFutureShops = true, Clip = "hide", Prices = new BelloPrice[0] };
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(gone, ProtocolRevision));
            client.TickBelloReactions();
            Check(replica.GoneEntries == 1 && !replica.cat.activeSelf && !replica.Keeper.specRigidbody.enabled,
                "Gone uses native keeper and cat cleanup");
            Check(replica.Items[0].Stocks == 1, "Gone removes ordinary stock once through native stock result");
            gone.Sequence++;
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(gone, ProtocolRevision));
            client.TickBelloReactions();
            Check(replica.GoneEntries == 1 && replica.Items[0].Stocks == 1, "repeated Gone cannot repeat side effects");
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(warning, ProtocolRevision));
            client.TickBelloReactions();
            Check(replica.StateValue == 5, "old packet cannot resurrect removed shop");
            gone.Sequence++;
            gone.TeleportCompleted = true;
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(gone, ProtocolRevision));
            client.TickBelloReactions();
            gone.Sequence++;
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(gone, ProtocolRevision));
            client.TickBelloReactions();
            Check(GameManager.Instance.PrimaryPlayer.Escapes == 1, "native timeout exit is projected once on occupying client");

            BaseShopController specialReplica = new BaseShopController(31, room);
            specialReplica.Items[0].SetsFlagOnSteal = true;
            client = Start(true, specialReplica);
            BelloReactionFrame specialGone = new BelloReactionFrame { Shop = 31, Sequence = 1, State = BelloShopState.Gone,
                HitCount = 3, Prices = new BelloPrice[] { new BelloPrice { Index = 0, Current = 20, Override = 0 } } };
            client.HandleBelloReaction(BelloReactionWire.WriteReaction(specialGone, ProtocolRevision));
            client.TickBelloReactions();
            Check(!specialReplica.Items[0].Acquired && specialReplica.Items[0].Stocks == 0
                && specialReplica.Items[0].OverridePrice == 0, "host native special unlock remains stock at zero price");
            Check(GameStatsManager.Instance.FlagSets == 1, "native special item unlock flag follows host Gone result");
            client.ClearBelloReactions();
            Check(client.belloBindings.Count == 0 && client.belloReactions.Count == 0
                && specialReplica.Keeper.aiAnimator.enabled && specialReplica.Keeper.spriteAnimator.enabled,
                "floor clear drops only Bello state and restores owned animators");

            hostShop = new BaseShopController(41, room);
            host = Start(false, hostShop);
            host.BindBello(hostShop);
            Projectile prefab = new Projectile();
            hostShop.Keeper.bulletBank.Bullets.Add(new AIBulletBank.Entry { BulletObject = new GameObject { component = prefab } });
            host.IndexBelloBulletTemplates();
            Check(host.trapBulletTemplates[0x12345678] == prefab && host.trapBulletKinds[0x12345678] == 0,
                "ordinary Bello exact native bank prefab enters existing projectile index");
            BelloBankProjectilePostfix(hostShop.Keeper.bulletBank, "default", new GameObject { component = new Projectile() });
            Check(host.Registered == 1 && host.RegisteredOwner == 65535 && host.RegisteredTemplate == 0x5678
                && host.RegisteredModule == 0x34 && host.RegisteredVariant == 0x12, "real Bello bank spawn joins existing authoritative projectile channel");
            BelloBankProjectilePostfix(new AIBulletBank(), "default", new GameObject { component = new Projectile() });
            Check(host.Registered == 1, "unrelated no actor bank is not admitted as Bello");
            AIBulletBank temporary = new AIBulletBank { gameActor = hostShop.Keeper };
            temporary.Bullets.Add(hostShop.Keeper.bulletBank.Bullets[0]);
            BelloBankProjectilePostfix(temporary, "default", new GameObject { component = new Projectile() });
            Check(host.Registered == 2, "native temporary bullet-script bank keeps Bello owner association");
            NetworkProjectile replicatedShot = new NetworkProjectile { owner = 65535, projectile = new Projectile() };
            host.ApplyBelloProjectileOwner(replicatedShot);
            Check(replicatedShot.projectile.OwnerName == "Bello", "Bello projectile death attribution uses native localized owner name");
            host.IsClient = true;
            BelloBankProjectilePostfix(hostShop.Keeper.bulletBank, "default", new GameObject { component = new Projectile() });
            Check(host.Registered == 2, "client never owns Bello hostile projectiles");
            host.IsClient = false;
            peer = new Peer { assignedSlot = 2, Room = room };
            host.remotePlayers[2] = peer;
            host.Report(peer, 41, 200, false);
            host.RemoveBelloParticipant(2);
            Check(!host.belloRemoteFiring.ContainsKey(2), "participant removal clears firing state");
            peer = new Peer { assignedSlot = 2, Room = room };
            host.remotePlayers[2] = peer;
            host.Report(peer, 41, 1, true);
            Check(host.belloRemoteFiring.ContainsKey(2), "replacement client first firing fact is not blocked by old slot sequence");

            MethodInfo getter = HarmonyLib.AccessTools.PropertyGetter(typeof(BaseShopController), "State");
            Label label = new DynamicMethod("presence", typeof(void), Type.EmptyTypes).GetILGenerator().DefineLabel();
            List<HarmonyLib.CodeInstruction> nativePresence = new List<HarmonyLib.CodeInstruction> {
                new HarmonyLib.CodeInstruction(OpCodes.Ldarg_0), new HarmonyLib.CodeInstruction(OpCodes.Call, getter),
                new HarmonyLib.CodeInstruction(OpCodes.Ldc_I4_2), new HarmonyLib.CodeInstruction(OpCodes.Bne_Un, label),
                new HarmonyLib.CodeInstruction(OpCodes.Ldc_I4_0), new HarmonyLib.CodeInstruction(OpCodes.Stloc_0) };
            nativePresence[4].labels.Add(label);
            List<HarmonyLib.CodeInstruction> patched = new List<HarmonyLib.CodeInstruction>(BelloShopUpdateTranspiler(nativePresence));
            Check(patched.Count == 7 && patched[4].opcode == OpCodes.Ldarg_0 && patched[4].labels.Contains(label)
                && Equals(patched[5].operand, HarmonyLib.AccessTools.Method(typeof(EtgMultiplayerPlugin), "BelloRemoteShopPresence")),
                "presence transpiler seeds native Hostile presence bool and preserves labels");
            List<HarmonyLib.CodeInstruction> originalFields = new List<HarmonyLib.CodeInstruction> {
                new HarmonyLib.CodeInstruction(OpCodes.Ldfld, belloItemsField) };
            patched = new List<HarmonyLib.CodeInstruction>(BelloGoneItemsTranspiler(originalFields));
            Check(patched[0].opcode == OpCodes.Call && Equals(patched[0].operand,
                HarmonyLib.AccessTools.Method(typeof(EtgMultiplayerPlugin), "BelloItemsForState")),
                "Gone native special-stock loop is scoped to authority result projection");
            host.sessionStarted = false;
            Check(TestMayFire(hostShop) && BelloShopUpdatePrefix(hostShop), "offline native shop paths are unchanged");

            byte[] firingPacket = BelloReactionWire.WriteFiring(new BelloFiringFact { Slot = 1, Shop = 11, Sequence = 1, IsFiring = true }, ProtocolRevision);
            for (int index = 0; index < firingPacket.Length; index++)
            {
                if (index != 4 && index != 5 && index != 6 && index != 7 && index != 16 && index < 17) continue;
                byte[] malformed = (byte[])firingPacket.Clone();
                malformed[index] = 255;
                Check(!BelloReactionWire.TryReadFiring(malformed, ProtocolRevision, out fact), "malformed firing field " + index);
            }
            Check(!BelloReactionWire.TryReadFiring(null, ProtocolRevision, out fact)
                && !BelloReactionWire.TryReadFiring(new byte[1], ProtocolRevision, out fact), "short firing boundary is rejected");
            firingPacket = BelloReactionWire.WriteFiring(new BelloFiringFact { Slot = 1, Sequence = 1, IsFiring = true }, ProtocolRevision);
            Check(!BelloReactionWire.TryReadFiring(firingPacket, ProtocolRevision, out fact), "firing cannot name no shop");
            firingPacket = BelloReactionWire.WriteFiring(new BelloFiringFact { Slot = 1, Shop = 11, IsFiring = true }, ProtocolRevision);
            Check(!BelloReactionWire.TryReadFiring(firingPacket, ProtocolRevision, out fact), "zero sequence is rejected");
            BelloReactionFrame decoded;
            byte[] statePacket = BelloReactionWire.WriteReaction(hostile, ProtocolRevision);
            Check(BelloReactionWire.TryReadReaction(statePacket, ProtocolRevision, out decoded)
                && decoded.Prices[0].Current == 20 && decoded.HitCount == 3, "reaction codec round trips typed product state");
            statePacket[16] = 255;
            Check(!BelloReactionWire.TryReadReaction(statePacket, ProtocolRevision, out decoded), "invalid state is rejected once at wire boundary");
            statePacket = BelloReactionWire.WriteReaction(new BelloReactionFrame { Shop = 1, Sequence = 1,
                Prices = new BelloPrice[] { new BelloPrice { Index = 0 }, new BelloPrice { Index = 0 } } }, ProtocolRevision);
            Check(!BelloReactionWire.TryReadReaction(statePacket, ProtocolRevision, out decoded), "duplicate item indices are rejected");
            statePacket = BelloReactionWire.WriteReaction(new BelloReactionFrame { Shop = 1, Sequence = 1,
                Prices = new BelloPrice[] { new BelloPrice { Index = 64 } } }, ProtocolRevision);
            Check(!BelloReactionWire.TryReadReaction(statePacket, ProtocolRevision, out decoded), "out of range stock index is rejected");
            statePacket = BelloReactionWire.WriteReaction(new BelloReactionFrame { Shop = 1, Sequence = 1, Facing = float.NaN }, ProtocolRevision);
            Check(!BelloReactionWire.TryReadReaction(statePacket, ProtocolRevision, out decoded), "nonfinite facing is rejected");
            statePacket = BelloReactionWire.WriteReaction(hostile, ProtocolRevision);
            statePacket[18] = 64;
            Check(!BelloReactionWire.TryReadReaction(statePacket, ProtocolRevision, out decoded), "unknown state flags are rejected");
            statePacket = BelloReactionWire.WriteReaction(hostile, ProtocolRevision);
            statePacket[7] = 162;
            Check(!BelloReactionWire.TryReadReaction(statePacket, ProtocolRevision, out decoded), "other protocol revision is rejected");
            Check(BelloReactionWire.MaxPacketSize + 36 < 1200, "reaction fits the existing world datagram budget");

            BaseShopController heldShop = new BaseShopController(51, room);
            host = Start(false, heldShop);
            peer = new Peer { assignedSlot = 1, Room = otherRoom };
            host.remotePlayers[1] = peer;
            host.Report(peer, 51, 1, true);
            Check(heldShop.Hits == 1 && BelloRemoteShopPresence(heldShop),
                "paired native shop and firing report is usable before the separate pose stream catches up");
            heldShop.Advance(2.01f);
            Time.unscaledTime = 0.1f;
            BelloShopUpdatePostfix(heldShop);
            Check(heldShop.StateValue == 1, "held remote firing progresses native reaction without a second projectile event");
            host.Report(peer, 51, 2, false);
            heldShop.Advance(2.01f);
            BelloShopUpdatePostfix(heldShop);
            Check(heldShop.StateValue == 1, "released final field prevents continued hostility");
            host.Report(peer, 51, 1, true);
            BelloShopUpdatePostfix(heldShop);
            Check(heldShop.StateValue == 1, "older firing fact cannot overwrite a newer release");
            host.Report(peer, 51, 3, true);
            heldShop.Advance(2.01f);
            Time.unscaledTime = 2f;
            BelloShopUpdatePostfix(heldShop);
            Check(heldShop.StateValue == 2, "terminal hostile state is not modified by stale firing");
            Check(!BelloRemoteShopPresence(heldShop), "stale paired shop report expires through existing presence policy");
            host.ClearBelloReactions();
            Check(host.belloRemoteFiring.Count == 0, "floor reset discards remote firing input");
            Console.WriteLine("BELLO_PRODUCT checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
    public static class BelloReactionTestProgram
    {
        public static int Main()
        {
            try { return EtgMultiplayerPlugin.RunBelloCases(); }
            catch (Exception error)
            {
                Console.WriteLine(error.GetType().FullName + ": " + error.Message);
                Console.WriteLine(error.StackTrace);
                if (error.InnerException != null)
                    Console.WriteLine(error.InnerException.GetType().FullName + ": " + error.InnerException.Message);
                return 1;
            }
        }
    }
}
