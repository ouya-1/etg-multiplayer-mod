using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Mono.Cecil;
using Dungeonator;
using UnityEngine;
using EmitOpCodes = System.Reflection.Emit.OpCodes;

namespace UnityEngine
{
    public class Object
    {
        private static readonly List<Object> all = new List<Object>();
        private static int nextId;
        private readonly int identity = ++nextId;
        public bool destroyed;
        public Object() { all.Add(this); }
        public int GetInstanceID() { return identity; }
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
        public static void ResetRegistry() { all.Clear(); }
        public static T[] FindObjectsOfType<T>() where T : Object
        {
            List<T> found = new List<T>();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] == null || all[i].destroyed) continue;
                T typed = all[i] as T;
                if (typed != null) found.Add(typed);
            }
            return found.ToArray();
        }
    }

    public class Component : Object
    {
        public string name;
        public GameObject gameObject;
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
        public T GetComponent<T>() where T : Component
        {
            return gameObject != null ? gameObject.GetComponent<T>() : null;
        }
    }

    public class Transform : Component
    {
        public Vector3 position;
    }

    public class GameObject : Object
    {
        public readonly Transform transform;
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public bool activeSelf;
        public GameObject()
        {
            transform = new Transform();
            transform.gameObject = this;
            activeSelf = true;
        }
        public void Add(Component component)
        {
            component.gameObject = this;
            components[component.GetType()] = component;
        }
        public T GetComponent<T>() where T : Component
        {
            Component component;
            return components.TryGetValue(typeof(T), out component) ? (T)component : null;
        }
        public void SetActive(bool value) { activeSelf = value; }
    }

    public sealed class Coroutine : Object { }

    public class MonoBehaviour : Component
    {
        public readonly List<IEnumerator> started = new List<IEnumerator>();
        public readonly List<IEnumerator> running = new List<IEnumerator>();
        public readonly List<IEnumerator> stopped = new List<IEnumerator>();
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            started.Add(routine);
            if (routine.MoveNext()) running.Add(routine);
            return new Coroutine();
        }
        public void StopCoroutine(IEnumerator routine)
        {
            stopped.Add(routine);
            running.Remove(routine);
        }
    }

    public sealed class WaitForSeconds
    {
        public readonly float seconds;
        public WaitForSeconds(float value) { seconds = value; }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha)
        {
            r = red; g = green; b = blue; a = alpha;
        }
        public static Color white { get { return new Color(1f, 1f, 1f, 1f); } }
    }

    public static class Time
    {
        public static float unscaledTime = 10f;
        public static int frameCount;
    }

    public static class Mathf
    {
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int Round(float value) { return (int)Math.Round(value); }
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
        public static int Clamp(int value, int lower, int upper) { return Math.Max(lower, Math.Min(upper, value)); }
    }
}

public enum PlayerInputState { NoInput, AllInput }
public enum ColliderType { HitBox }

public sealed class HealthHaver : Component
{
    public float health = 6f, maximum = 6f, Armor;
    public bool IsVulnerable = true, PreventAllDamage;
    public bool IsDead { get { return health <= 0f && Armor <= 0f; } }
    public bool IsAlive { get { return !IsDead; } }
    public void FullHeal() { health = maximum; }
    public void ForceSetCurrentHealth(float value) { health = value; }
    public void TriggerInvulnerabilityPeriod(float seconds) { }
}

public sealed class SpeculativeRigidbody : Component
{
    public bool enabled = true;
    public bool CollideWithOthers = true;
    public bool CollideWithTileMap = true;
    public Vector2 Velocity;
    public Vector2 GetUnitCenter(ColliderType type) { return transform.position; }
    public void Reinitialize() { }
}

public sealed class PlayerSpriteRenderer { public bool enabled = true; }

public sealed class PlayerSprite
{
    public readonly PlayerSpriteRenderer renderer = new PlayerSpriteRenderer();
    public Color color = Color.white;
}

public sealed class ChestSpriteRenderer { public bool enabled = true; }

public sealed class ChestSprite
{
    private readonly Chest chest;
    public readonly ChestSpriteRenderer renderer = new ChestSpriteRenderer();
    public ChestSprite(Chest owner) { chest = owner; }
    public Vector2 WorldBottomCenter { get { return chest.transform.position; } }
}

public sealed class MockSpriteAnimator : Component
{
    public string played;
    public void Play(string clip) { played = clip; }
    public void Stop() { }
}

public sealed class PlayerController : MonoBehaviour
{
    public Action<PlayerController, Chest> OnChestBroken;
    public readonly HealthHaver healthHaver;
    public readonly SpeculativeRigidbody specRigidbody;
    public readonly PlayerSprite sprite = new PlayerSprite();
    public readonly MockSpriteAnimator spriteAnimator;
    public readonly HashSet<string> inputs = new HashSet<string>();
    public bool ForceZeroHealthState;
    public bool IsGhost;
    public int resurrectionCalls;
    public int nativeOuterStarts;
    public int nativeFullHeal;
    public int nativeDisposals;
    public int deadFlagClears;
    public Vector2 lastResurrectionPoint;
    private RoomHandler m_currentRoom, m_roomBeforeExit, m_previousExitLinkedRoom;
    private bool m_inExitLastFrame;
    public bool InExitCell;
    public object CurrentExitCell;
    public PlayerInputState CurrentInputState = PlayerInputState.AllInput;

    public PlayerController()
    {
        gameObject = new GameObject();
        gameObject.Add(this);
        healthHaver = new HealthHaver();
        gameObject.Add(healthHaver);
        specRigidbody = new SpeculativeRigidbody();
        gameObject.Add(specRigidbody);
        spriteAnimator = new MockSpriteAnimator();
        gameObject.Add(spriteAnimator);
    }

    public void ClearInputOverride(string reason) { inputs.Remove(reason); }
    public void SetInputOverride(string reason) { inputs.Add(reason); }

    public void ResurrectFromChest(Vector2 chestBottomCenter)
    {
        resurrectionCalls++;
        lastResurrectionPoint = chestBottomCenter;
        Chest.ToggleCoopChests(false);
        EtgMultiplayer.EtgMultiplayerPlugin.StartChestNativeRevival(this, NativeChestOuter());
    }

    private IEnumerator NativeChestOuter()
    {
        try
        {
            nativeOuterStarts++;
            yield return "fake-native-outer";
            healthHaver.health = 6f;
            healthHaver.Armor = ForceZeroHealthState ? 6f : 0f;
            healthHaver.IsVulnerable = true;
            nativeFullHeal++;
            yield return "fake-native-full-tail";
        }
        finally { nativeDisposals++; }
    }

    public void ClearDeadFlags()
    {
        CurrentInputState = PlayerInputState.AllInput;
        deadFlagClears++;
    }
}

public sealed class MajorBreakable : Component
{
    public bool IsDestroyed;
    public bool usesTemporaryZeroHitPointsState;
    public int breakCalls;
    public bool lastReplayFlag;
    public GameManager.GameType lastReplayGameType;
    public void Break(Vector2 direction)
    {
        breakCalls++;
        lastReplayFlag = EtgMultiplayer.EtgMultiplayerPlugin.FxObservedChestBreak();
        lastReplayGameType = EtgMultiplayer.EtgMultiplayerPlugin.FxObservedGameType();
        IsDestroyed = true;
    }
}

public sealed class tk2dSpriteAnimator : Component
{
    public void Play() { throw new NotSupportedException("RAT animation is outside the chest revival fixture."); }
}

public static class StaticReferenceManager
{
    public static IEnumerable<Chest> AllChests { get { return UnityEngine.Object.FindObjectsOfType<Chest>(); } }
}

public class PassiveItem
{
    public static bool IsFlagSetAtAll(Type type) { return false; }
}

public sealed class ChestBrokenImprovementItem : PassiveItem { }

public sealed class Chest : MonoBehaviour
{
    public enum SpecialChestIdentifier { NORMAL, RAT }
    private static bool m_IsCoopMode;
    private static readonly List<bool> toggles = new List<bool>();
    public readonly MajorBreakable majorBreakable;
    public readonly MockSpriteAnimator spriteAnimator;
    public readonly ChestSprite sprite;
    public bool pickedUp;
    public bool IsOpen;
    public bool IsLocked;
    public bool IsLockBroken;
    public bool IsGlitched;
    public bool IsBroken, IsSealed;
    public bool IsTruthChest { get { return false; } }
    public SpecialChestIdentifier ChestIdentifier;
    public tk2dSpriteAnimator[] SubAnimators;
    private string overrideOpenAnimName;
    public string openAnimName = "open";
    public int openCalls;
    public int unlockCalls;
    public int transformStarts;
    public int transformDisposals;
    public bool lastTransformUnbecome;

    public Chest()
    {
        gameObject = new GameObject();
        gameObject.Add(this);
        majorBreakable = new MajorBreakable();
        gameObject.Add(majorBreakable);
        spriteAnimator = new MockSpriteAnimator();
        gameObject.Add(spriteAnimator);
        sprite = new ChestSprite(this);
    }

    public static void ToggleCoopChests(bool coopDead)
    {
        m_IsCoopMode = coopDead;
        toggles.Add(coopDead);
    }

    public static void ResetForTest()
    {
        m_IsCoopMode = false;
        toggles.Clear();
    }

    public static int ToggleCount(bool value)
    {
        int count = 0;
        for (int i = 0; i < toggles.Count; i++)
            if (toggles[i] == value) count++;
        return count;
    }

    private IEnumerator HandleCoopChestTransform(bool unbecome)
    {
        transformStarts++;
        lastTransformUnbecome = unbecome;
        try
        {
            yield return "fake-coop-transform-wait";
            overrideOpenAnimName = unbecome ? string.Empty : "coop_chest_open";
            yield return "fake-coop-transform-applied";
        }
        finally { transformDisposals++; }
    }

    protected void Open(PlayerController player)
    {
        openCalls++;
        pickedUp = true;
        IsOpen = true;
    }

    private void Unlock() { unlockCalls++; }
    private void BecomeCoopChest() { }
    private void UnbecomeCoopChest() { }
    private IEnumerator GiveCoopPartnerBack(bool doDelay = true) { yield break; }
}

public sealed class GameManager : Component
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public PlayerController SecondaryPlayer;
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer, SecondaryPlayer }; } }
    public Dungeon Dungeon;
    public bool IsPaused;
    public GameType CurrentGameType { get; set; }
    public int NumberOfLivingPlayers { get; set; }
    public GameManager()
    {
        gameObject = new GameObject();
        gameObject.Add(this);
        Dungeon = new Dungeon();
    }
    public PlayerController GetOtherPlayer(PlayerController player)
    {
        if (player == PrimaryPlayer) return SecondaryPlayer;
        if (player == SecondaryPlayer) return PrimaryPlayer;
        return null;
    }
}

public sealed class Dungeon : MonoBehaviour
{
    public Dungeon()
    {
        gameObject = new GameObject();
        gameObject.Add(this);
    }
}

public sealed class MinorBreakable : Component
{
    public bool IsBroken;
    public bool goopsOnBreak;
    public bool canSpawnFairy;
    public void Break() { IsBroken = true; }
}

public sealed class BreakableObject : Component
{
    public void Break() { }
}

public sealed class BreakableColumn : Component { }
public sealed class BasicTrapController : Component { public void Trigger() { } }
public sealed class HangingObjectController : Component { }
public sealed class FlippableCover : Component { }

public static class AkSoundEngine
{
    public static readonly List<string> events = new List<string>();
    public static void PostEvent(string name, GameObject source) { events.Add(name); }
}

public static class Exploder
{
    public static void DoRadialKnockback(Vector3 position, float force, float radius) { }
}

namespace Dungeonator
{
    public sealed class RoomArea { public IntVector2 basePosition; }

    public sealed class RoomHandler
    {
        public static readonly RoomHandler Shared = new RoomHandler();
        public readonly RoomArea area = new RoomArea();
        public bool registered;
        public int deregistrations;
        public bool IsRegistered(Component component) { return registered; }
        public void DeregisterInteractable(Component component) { deregistrations++; }
    }

    public static class RoomExtensions
    {
        public static RoomHandler GetAbsoluteRoom(this Vector2 position) { return RoomHandler.Shared; }
        public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return RoomHandler.Shared; }
    }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Zero { get { return new IntVector2(0, 0); } }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private void HandleNpcBlocknerState(byte[] packet)
        { throw new NotSupportedException("Blockner state is outside the chest revival fixture."); }
        private sealed class NpcPersonalRewardSource
        { public PlayerController player; public uint variantRequest; public bool variantApplying; }
        private static NpcPersonalRewardSource NpcPersonalSource(Component component) { return null; }
        private static bool IsNpcPersonalReward(Component component) { return false; }
        private bool CanUseLocalNpc(PlayerController player) { throw new NotSupportedException("Personal NPC chest is outside the revival fixture."); }
        private bool RequestNpcPersonalVariant(Chest chest, object contents, bool glitch)
        { throw new NotSupportedException("Personal NPC variant is outside the revival fixture."); }
        public static EtgMultiplayerPlugin Instance;
        private const byte EnvironmentTruthChestUnsealed = 8;
        private const byte EnvironmentSellPit = 16;
        private bool IsClient { get; set; }
        private bool hosting;
        private bool sessionStarted;
        private byte mySlot;
        private int myFloor;
        private int hostFloorCounter;
        private bool settlementPending;
        private bool settlementFinalized;
        private bool victorySettlementRequested;
        private bool settlementVisible;
        private byte terminalSettlementPhase;
        private byte[] finalSettlementPacket;
        private bool nativeDeathPageOwnsSettlement;
        private bool panelOpen;
        private Guid participantId;
        private uint statsRevision;
        private float statsTimer;
        private uint vitalsRevision;
        private float vitalsBroadcastTimer;
        private bool localCloneWaiting, localGunSoulWaiting;
        private struct WaitBoundary { public byte Slot; }
        private WaitBoundary reconnectWait; // This revival fixture models a running world.
        private object gunSoulReset;
        private bool localHeroEligible;
        private int heroSacrificeSlot = -1;
        private PlayerController heroSacrificePlayer;
        private IEnumerator heroSacrificeRoutine;
        private PlayerController cookieRevivingPlayer;
        private IEnumerator cookieRevival;
        private PlayerController bossRevivingPlayer;
        private IEnumerator bossRevival;
        private long coopLifeStaleSlots;
        private long environmentColumnRegressions;
        private int environmentReplaysThisFrame;
        private bool replayingTrap;
        private bool replayingEnvironment;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<long, Component> fxEnvironmentTargets = new Dictionary<long, Component>();
        private readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
        private sealed class PendingChestCarry { public int sourceId; public bool sourceAccepted; }
        private readonly Dictionary<uint, PendingChestCarry> pendingChestCarries = new Dictionary<uint, PendingChestCarry>();
        private readonly List<byte[]> fxWorldPackets = new List<byte[]>();
        private int cookieStarts;
        private int ordinaryRestores;
        private int fullTailRestores;
        private int nativeRestoreCalls;
        private bool lastRestoreHeal;
        private bool fxThrowAtTail;
        private int fxTraversalStarts;
        private int fxEnvironmentRequests;
        private int fxLastEnvironmentRequestKind;
        private int fxLastEnvironmentRequestId;
        private Component fxLastEnvironmentRequestTarget;

        private sealed class PeerHandle
        {
            public int id;
            public override int GetHashCode() { return id; }
            public override bool Equals(object value)
            {
                PeerHandle other = value as PeerHandle;
                return other != null && other.id == id;
            }
        }

        private sealed class Peer
        {
            public int assignedSlot;
            public int floor = 2;
            public float lastRx;
            public float lastPacketTime = Time.unscaledTime;
            public bool recoveryRequired;
            public bool hasPos = true;
            public Vector2 netPos;
            public HashSet<uint> environmentLedger = new HashSet<uint>();
        }

        private sealed class PlayerRunStats
        {
            public double damageTaken;
            public int deaths;
            public int revives;
            public int revision;
            public string cardItemsText;
        }

        private Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();

        internal static void FxResetWorld()
        {
            UnityEngine.Object.ResetRegistry();
            Chest.ResetForTest();
            AkSoundEngine.events.Clear();
            Time.unscaledTime = 10f;
            RoomHandler.Shared.registered = false;
            RoomHandler.Shared.deregistrations = 0;
        }

        internal static EtgMultiplayerPlugin FxEndpoint(bool client, int slot, bool robot)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.IsClient = client;
            plugin.hosting = !client;
            plugin.sessionStarted = true;
            plugin.mySlot = (byte)slot;
            plugin.myFloor = 2;
            plugin.hostFloorCounter = 2;
            plugin.participantId = FxSlotId(slot);
            plugin.localVitals = new PlayerVitals();
            plugin.localDowned = false;
            plugin.localLifePhase = LifePhaseAlive;
            Instance = plugin;
            GameManager gm = new GameManager();
            gm.PrimaryPlayer = new PlayerController { ForceZeroHealthState = robot };
            gm.PrimaryPlayer.transform.position = new Vector3(slot * 10f, 3f, 0f);
            gm.SecondaryPlayer = new PlayerController();
            gm.CurrentGameType = GameManager.GameType.SINGLE_PLAYER;
            gm.NumberOfLivingPlayers = 2;
            GameManager.Instance = gm;
            for (int remote = 1; remote <= MaxPeers; remote++)
            {
                Peer peer = new Peer
                {
                    assignedSlot = remote,
                    floor = 2,
                    lastRx = 0f,
                    lastPacketTime = Time.unscaledTime,
                    netPos = new Vector2(remote * 10f, 3f)
                };
                plugin.remotePlayers[remote] = peer;
                if (!client)
                {
                    PeerHandle handle = new PeerHandle { id = remote };
                    plugin.peers[handle] = peer;
                }
            }
            return plugin;
        }

        private static Guid FxSlotId(int slot)
        {
            return new Guid("00000000-0000-0000-0000-" + (slot + 1).ToString("D12"));
        }

        internal CoopRevivalKind FxLifeRevival(int slot) { return GetCoopLife(slot).revival; }
        internal bool FxLifeDowned(int slot) { return GetCoopLife(slot).downed; }
        internal byte FxLifePhase(int slot) { return GetCoopLife(slot).phase; }
        internal int FxLocalLifePhase { get { return localLifePhase; } }
        internal int FxHostFloor { get { return hostFloorCounter; } }
        internal void FxSetHostFloor(int floor) { hostFloorCounter = floor; }
        internal uint FxReceivedLifeRevision { get { return receivedCoopLifeRevision; } }
        internal byte[] FxBuildLifePacket() { return BuildCoopLifePacket(); }
        internal void FxHandleLife(byte[] packet) { HandleCoopLife(packet); }
        internal void FxApplyLocal() { ApplyLocalCoopRevival(); }

        internal void FxDown(int slot, int death)
        {
            CoopLife life = GetCoopLife(slot);
            life.identity = FxSlotId(slot);
            life.deaths = death;
            life.revivedDeaths = death - 1;
            life.downed = true;
            life.revival = CoopRevivalKind.Ordinary;
            life.anchor = new Vector2(slot * 10f, 3f);
            SetLifePhase(life, LifePhaseDowned, LifeReasonLethal);
            if (slot != (IsClient ? mySlot : 0)) return;
            localDowned = true;
            localVitals.deaths = death;
            localVitals.sequence++;
            participantId = FxSlotId(slot);
            coopProtectedPlayer = GameManager.Instance.PrimaryPlayer;
            coopProtectedPlayerId = coopProtectedPlayer.GetInstanceID();
            coopProtectedPlayer.healthHaver.health = 0f;
            coopProtectedPlayer.healthHaver.Armor = 0f;
            coopProtectedPlayer.healthHaver.PreventAllDamage = true;
            coopProtectedPlayer.healthHaver.IsVulnerable = false;
            coopProtectedPlayer.CurrentInputState = PlayerInputState.NoInput;
            coopProtectedPlayer.inputs.Add(CoopDownInput);
            coopProtectedPlayer.specRigidbody.enabled = false;
            coopProtectedPlayer.sprite.renderer.enabled = false;
        }

        internal void FxProvisionCommitted(int slot, CoopRevivalKind kind)
        {
            CoopLife life = GetCoopLife(slot);
            life.identity = FxSlotId(slot);
            life.deaths = 1;
            life.revivedDeaths = 1;
            life.reviveFloor = IsClient ? myFloor : hostFloorCounter;
            life.downed = false;
            life.revival = kind;
            life.anchor = new Vector2(slot * 10f, 3f);
            SetLifePhase(life, LifePhaseReviveCommitted, LifeReasonCommitted);
            if (slot != (IsClient ? mySlot : 0)) return;
            localDowned = true;
            localVitals.deaths = 1;
            participantId = FxSlotId(slot);
            coopProtectedPlayer = GameManager.Instance.PrimaryPlayer;
            coopProtectedPlayerId = coopProtectedPlayer.GetInstanceID();
            coopProtectedPlayer.healthHaver.health = 0f;
            coopProtectedPlayer.healthHaver.Armor = 0f;
            coopProtectedPlayer.healthHaver.IsVulnerable = false;
        }

        internal bool FxCommit(int slot, CoopRevivalKind kind)
        {
            return CommitCoopRevival(slot, GetCoopLife(slot).deaths, -1, hostFloorCounter, kind);
        }

        internal int FxFindTarget(Vector2 origin) { return FindChestRevivalTarget(origin); }

        internal IEnumerator FxExchange(Chest chest, bool delay) { return RunChestExchange(chest, delay); }

        internal IEnumerator FxChestRoutine() { return chestRevival; }

        internal void FxClearChest() { ClearChestRevival(); }

        internal void FxChangeChest(Chest chest, bool coop) { ChangeCoopChest(chest, coop); }

        internal object FxTransform(Chest chest)
        {
            CoopChestTransform transform;
            return coopChestTransforms.TryGetValue(chest, out transform) ? transform : null;
        }

        internal bool FxTransformActive(Chest chest)
        {
            CoopChestTransform transform;
            return coopChestTransforms.TryGetValue(chest, out transform) && transform.routine != null;
        }

        internal IEnumerator FxTransformRoutine(Chest chest)
        {
            CoopChestTransform transform;
            return coopChestTransforms.TryGetValue(chest, out transform) ? transform.routine : null;
        }

        internal int FxEnvironmentId(byte kind, Component component) { return EnvironmentId(kind, component); }

        internal void FxRegisterEnvironmentTarget(int id, Component target) { fxEnvironmentTargets[id] = target; }

        internal void FxResetReplayBudget() { environmentReplaysThisFrame = 0; }

        private byte[] FxPublish(EnvironmentState state, byte status)
        {
            fxWorldPackets.Clear();
            PublishEnvironmentState(state, status);
            return fxWorldPackets.Count == 0 ? null : fxWorldPackets[fxWorldPackets.Count - 1];
        }

        internal byte[] FxLastWorldPacket()
        {
            return fxWorldPackets.Count == 0 ? null : fxWorldPackets[fxWorldPackets.Count - 1];
        }

        internal void FxSetMode(bool enabled) { SetCoopChestMode(enabled); }

        internal void FxSetReplayBreak(bool enabled) { replayingCoopChestBreak = enabled; }
        internal void FxSetSession(bool value) { sessionStarted = value; }
        internal void FxSetClient(bool value) { IsClient = value; }

        internal void FxSetFloor(int floor) { myFloor = floor; }

        internal void FxUpdateMode() { UpdateCoopChestMode(); }
        internal void FxFreeze(byte kind, Component component) { FreezeEnvironmentId(kind, component); }
        internal int FxComputeId(byte kind, Component component) { return ComputeEnvironmentId(kind, component); }
        internal bool FxOpenChest(int id, Vector2 position) { return OpenChestForClient(id, position) == EnvironmentAckApplied; }
        internal bool FxTryReplayChest(int id, Vector2 position) { return TryReplayChestOpen(id, position); }
        internal void FxHandleEnvironment(byte[] packet) { HandleEnvironmentState(packet); }
        internal void FxSeedEnvironmentState(int id, byte kind, uint revision, Vector2 position,
            bool coopChest, bool chestRevival)
        {
            environmentStates[id] = new EnvironmentState
            {
                id = id,
                kind = kind,
                revision = revision,
                position = position,
                coopChest = coopChest,
                chestRevival = chestRevival
            };
        }
        internal void FxSetEnvironmentStatus(int id, byte status)
        {
            environmentStates[id].lastStatus = status;
        }
        internal bool FxStateCoopChest(int id)
        {
            EnvironmentState state;
            return environmentStates.TryGetValue(id, out state) && state.coopChest;
        }
        internal bool FxStateChestRevival(int id)
        {
            EnvironmentState state;
            return environmentStates.TryGetValue(id, out state) && state.chestRevival;
        }

        internal void FxSetPeerFloor(int slot, int floor) { remotePlayers[slot].floor = floor; }

        internal void FxSetPeerPosition(int slot, Vector2 position) { remotePlayers[slot].netPos = position; }

        internal void FxSetPeerStale(int slot, bool stale)
        {
            remotePlayers[slot].lastPacketTime = stale ? Time.unscaledTime - 2f : Time.unscaledTime;
        }

        internal void FxDisconnectPeer(int slot)
        {
            remotePlayers[slot].lastRx = PeerTimeout + 1f;
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot == slot) peer.lastRx = PeerTimeout + 1f;
        }

        internal void FxSetCommittedPublished(int slot)
        {
            GetCoopLife(slot).committedPublished = true;
        }

        internal void FxSetLifeCommitted(int slot, CoopRevivalKind kind)
        {
            CoopLife life = GetCoopLife(slot);
            life.revival = kind;
            SetLifePhase(life, LifePhaseReviveCommitted, LifeReasonCommitted);
        }

        internal bool FxTeamWiped(int fallingSlot) { return CoopTeamWiped(fallingSlot); }

        private PlayerVitals FxVitals(int death, byte flags, uint sequence)
        {
            return new PlayerVitals
            {
                sequence = sequence,
                flags = flags,
                deaths = death,
                maximum = 6f,
                health = flags == 0 ? 6f : 0f,
                hitboxSize = new Vector2(1f, 2f),
                lastPacket = Time.unscaledTime
            };
        }

        internal void FxAcceptVitalsState(int slot, int death, byte flags, uint sequence)
        {
            AcceptPlayerVitals(slot, FxVitals(death, flags, sequence));
        }
        internal byte[] FxPublishState(int id, byte kind, byte status, Vector2 position,
            bool coopChest, bool chestRevival)
        {
            EnvironmentState state = new EnvironmentState
            {
                id = id,
                kind = kind,
                revision = 1,
                position = position,
                coopChest = coopChest,
                chestRevival = chestRevival
            };
            return FxPublish(state, status);
        }
        internal byte[] FxPublishExistingState(int id, byte status)
        {
            EnvironmentState state;
            return environmentStates.TryGetValue(id, out state) ? FxPublish(state, status) : null;
        }
        internal static byte[] FxEnvironmentPacket(int id, byte kind, byte status, uint revision,
            byte flags, Vector2 position)
        {
            byte[] packet = new byte[EnvironmentPacketSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgEnvironmentState;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(revision), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(position.x), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(position.y), 0, packet, 20, 4);
            packet[24] = status;
            packet[25] = kind;
            packet[27] = flags;
            return packet;
        }

        internal static byte FxMsgEnvironment { get { return MsgEnvironmentState; } }
        internal static int FxEnvironmentPacketSize { get { return EnvironmentPacketSize; } }
        internal static byte FxEnvironmentChest { get { return EnvironmentChest; } }
        internal static byte FxEnvironmentMajor { get { return EnvironmentMajor; } }
        internal static byte FxEnvironmentOpened { get { return EnvironmentOpened; } }
        internal static byte FxEnvironmentBroken { get { return EnvironmentBroken; } }
        internal static byte FxMsgCoopLife { get { return MsgCoopLife; } }
        internal static int FxCoopLifeRecordSize { get { return CoopLifeRecordSize; } }
        internal static uint FxMagic { get { return Magic; } }
        internal static byte FxProtocolRevision { get { return ProtocolRevision; } }
        internal static byte FxLifePhaseAlive { get { return LifePhaseAlive; } }
        internal static byte FxLifePhaseRecovering { get { return LifePhaseRecovering; } }
        internal static byte FxLifePhaseReviveCommitted { get { return LifePhaseReviveCommitted; } }

        internal bool FxDeferred(int id) { return pendingEnvironmentReplays.ContainsKey(id); }

        internal int FxCookieStarts { get { return cookieStarts; } }
        internal int FxOrdinaryRestores { get { return ordinaryRestores; } }
        internal int FxFullTailRestores { get { return fullTailRestores; } }
        internal int FxNativeRestoreCalls { get { return nativeRestoreCalls; } }
        internal bool FxLastRestoreHeal { get { return lastRestoreHeal; } }
        internal int FxTraversalStarts { get { return fxTraversalStarts; } }
        internal int FxWorldPacketCount { get { return fxWorldPackets.Count; } }
        internal int FxDeferredCount { get { return pendingEnvironmentReplays.Count; } }
        internal int FxEnvironmentRequestCount { get { return fxEnvironmentRequests; } }
        internal int FxLastEnvironmentRequestKind { get { return fxLastEnvironmentRequestKind; } }
        internal int FxLastEnvironmentRequestId { get { return fxLastEnvironmentRequestId; } }
        internal Component FxLastEnvironmentRequestTarget { get { return fxLastEnvironmentRequestTarget; } }
        private void FxRecordEnvironmentRequest(Component component, byte kind)
        {
            fxEnvironmentRequests++;
            fxLastEnvironmentRequestKind = kind;
            fxLastEnvironmentRequestId = EnvironmentId(kind, component);
            fxLastEnvironmentRequestTarget = component;
        }
        internal bool FxCoopChestMode { get { return coopChestMode; } }
        internal IEnumerator FxNativeRevival { get { return chestNativeRevival; } }
        internal PlayerController FxChestRevivingPlayer { get { return chestRevivingPlayer; } }
        internal bool FxHasLifeState(int slot) { return coopLives.ContainsKey(slot); }
        internal bool FxHasRevision { get { return hasCoopLifeRevision; } }
        internal bool FxHasEnvironmentState(int id) { return environmentStates.ContainsKey(id); }

        internal void FxMarkChestCommitted(int slot)
        {
            CoopLife life = GetCoopLife(slot);
            life.downed = false;
            life.revivedDeaths = life.deaths;
            life.reviveFloor = hostFloorCounter;
            SetLifePhase(life, LifePhaseReviveCommitted, LifeReasonCommitted);
        }

        internal void FxMarkChestAlive(int slot)
        {
            CoopLife life = GetCoopLife(slot);
            life.downed = false;
            life.revivedDeaths = life.deaths;
            SetLifePhase(life, LifePhaseAlive, LifeReasonRecovered);
        }

        internal static bool FxObservedChestBreak()
        {
            return Instance != null && Instance.replayingCoopChestBreak;
        }

        internal static GameManager.GameType FxObservedGameType()
        {
            return CoopChestGameType(GameManager.Instance);
        }

        private void BroadcastRunPacket(byte[] packet) { }

        private void BroadcastWorldPacket(byte[] packet) { fxWorldPackets.Add(packet); }

        private void LogBoth(string message) { }

        private void BeginRevivalTraversalTrace() { fxTraversalStarts++; }

        private void RecoverCoopPitFall(PlayerController player) { }

        private void RestoreCoopStatusLayer(PlayerController player) { }

        private void ApplyHeroSacrificePause() { }

        private IEnumerator RunHeroSacrifice(PlayerController player) { yield break; }

        private IEnumerator RunCookieRevival(PlayerController player)
        {
            cookieStarts++;
            yield return "fake-cookie-native";
        }

        private void ClearBossRevival() { }
        private IEnumerator RunBossRevival(PlayerController player) { yield break; }

        private void RestoreCoopPlayerNative(PlayerController player, bool heal, bool ownsSnapshot,
            bool damage, bool collision, Color color, Action validate)
        {
            nativeRestoreCalls++;
            lastRestoreHeal = heal;
            if (heal)
            {
                ordinaryRestores++;
                if (player.ForceZeroHealthState) player.healthHaver.Armor = Mathf.Max(2f, player.healthHaver.Armor);
                else player.healthHaver.health = Mathf.Min(1f, player.healthHaver.maximum);
                player.healthHaver.IsVulnerable = true;
            }
            else fullTailRestores++;
            player.healthHaver.PreventAllDamage = damage;
            player.ClearInputOverride(CoopDownInput);
        }

        private PlayerRunStats GetRunStats(int slot)
        {
            PlayerRunStats stats;
            if (!runStats.TryGetValue(slot, out stats)) runStats[slot] = stats = new PlayerRunStats();
            return stats;
        }

        private Guid ParticipantForSlot(int slot) { return FxSlotId(slot); }

        private bool LocalVitalsReady() { return sessionStarted && (IsClient ? mySlot > 0 : hosting); }

        private bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        private static Guid ReadParticipantId(byte[] packet, int offset)
        {
            byte[] identity = new byte[16];
            Array.Copy(packet, offset, identity, 0, 16);
            return new Guid(identity);
        }

        private void ObserveCoopVitals(int slot, int deaths, bool down, Vector2? downAnchor, float ghostSpeed) { }
        private void ReleaseGhostCorpse(int slot) { }

        private bool EnvironmentReplayAllowed() { return true; }

        private bool ClientRecoveryEnvironmentHeld() { return false; }

        private void SendEnvironmentRequest(Component component, byte kind, float damage)
        {
            FxRecordEnvironmentRequest(component, kind);
        }

        private void NotePlayerCurse(int slot, byte value) { }

        private void NotePlayerMeters(int slot, byte value) { }

        private void ApplyCardItemsText(PlayerRunStats stats, string text) { stats.cardItemsText = text; }

        private bool EnvironmentSceneReady() { return true; }

        private void EnvironmentLogThrottled(string key, string message) { }

        private void DeferEnvironmentReplay(int id, byte[] packet) { pendingEnvironmentReplays[id] = (byte[])packet.Clone(); }

        private void ClearPendingEnvironmentReplay(int id) { pendingEnvironmentReplays.Remove(id); }

        private void ClearPendingEnvironmentRequestsForObject(int id, byte status = 0) { }

        private static Chest FindTruthChest(int id) { return null; }

        private static void ApplyTruthChestUnseal(Chest chest)
        { throw new NotSupportedException("Truth chest unseal is outside the chest revival fixture."); }

        private bool TryReplayTruthChestUnseal(int id)
        { throw new NotSupportedException("Truth chest replay is outside the chest revival fixture."); }

        private void RestoreTruthChestUnseal(Chest chest) { }

        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw new NotSupportedException(); }
        private bool TrySpawnFoldingTable(object spawn) { return false; }

        private BasicTrapController FindTrap(int id, Vector2 position) { return null; }

        private HangingObjectController FindHanging(int id, Vector2 position) { return null; }

        private bool CallHangingFall(HangingObjectController hanging)
        { throw new NotSupportedException("Hanging fall is outside the chest revival fixture."); }

        private bool TryReplayMajorHitPoints(int id, Vector2 position, float hitPoints) { return false; }

        private bool FindColumn(int id, Vector2 position, out BreakableColumn column)
        {
            column = null;
            return false;
        }

        private BreakableColumn FindColumn(int id, Vector2 position) { return null; }

        private bool ReplayColumnState(BreakableColumn column, byte status) { return false; }

        private bool PrepareKickableBreak(MinorBreakable minor, Vector2 position)
        { throw new NotSupportedException("Kickable break is outside the chest revival fixture."); }

        private bool BossRewardChestSpawning(Chest chest) { return false; }
        private bool TryReplayBossRewardChestBirth(int id)
        {
            if (environmentStates[id].bossRewardChest != null)
                throw new NotSupportedException("Boss reward birth is outside the chest revival fixture.");
            return true;
        }
        private bool TryReplayChestCarrySource(int id, Vector2 position)
        { throw new NotSupportedException("Carry replay is outside the chest revival fixture."); }

        private void HandleDemonFaceWaterState(DemonFaceWaterEvent state)
        { throw new NotSupportedException("Demon face water replay is outside the chest revival fixture."); }

        private void HandleTorchState(TorchEvent state)
        { throw new NotSupportedException("Torch replay is outside the chest revival fixture."); }

        private void HandleCursePotState(byte[] packet)
        { throw new NotSupportedException("Curse pot replay is outside the chest revival fixture."); }

        private void SendSellPitSnapshot(EnvironmentState state, byte[] packet)
        { throw new NotSupportedException("Sell pit delivery is outside the chest revival fixture."); }

        private void HandleSellPitState(byte[] packet)
        { throw new NotSupportedException("Sell pit replay is outside the chest revival fixture."); }

        private void TryReplayDragunBridge(EnvironmentState state) { }

        private void HandleCrestDoorState(byte[] packet) { }

        private void HandleKickableState(byte[] packet) { }

        private void HandleFireplaceState(byte[] packet) { }

        private void HandlePressureDoorState(byte[] packet) { }

        private void HandleRatTrapdoorState(object value) { }

        private void HandleRatMazeState(byte[] packet) { }

        private void HandleRatMazeInput(byte[] packet, Peer connection) { }

        private bool ClientEndingReplayRequired { get { return false; } }

        private bool RosterAllDead() { return false; }

        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source)
        {
            Component target;
            return fxEnvironmentTargets.TryGetValue(id, out target) ? target : null;
        }

        private static int KickableEnvironmentId(Component component) { return 0; }

        private static int TableId(FlippableCover cover)
        {
            return cover == null ? 0 : ComputeEnvironmentId(EnvironmentTableSpawn, cover);
        }

    }

    internal static class NativeOriginal
    {
        public static void Initialize() { }
        public static void OnBroken() { }
        public static void Open() { }
    }

    internal static class CrestDoorWire { public const byte EnvironmentKind = 8; }
    internal static class KickableWire { public const byte EnvironmentKind = 9; }
    internal static class FireplaceWire { public const byte EnvironmentKind = 10; }
    internal static class PressureDoorWire { public const byte EnvironmentKind = 11; }
    internal static class RatTrapdoorWire
    {
        public const byte EnvironmentKind = 19;
        public const byte State = 1;
        public const int Header = 40;
        public static object Read(byte[] packet) { return null; }
    }
    internal static class RatMazeWire { public const byte EnvironmentKind = 20; }

    public static class ChestRevivalTests
    {
        private static int checks;
        private static int failures;
        private static int nativeChestCallSites;
        private static readonly Dictionary<int, OpCode> EmitOpcodesByValue = BuildEmitOpcodes();
        private static readonly DynamicMethod NativeLabelMethod =
            new DynamicMethod("ChestRevivalNativeLabels", typeof(void), Type.EmptyTypes);
        private static readonly ILGenerator NativeLabelGenerator = NativeLabelMethod.GetILGenerator();

        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        private static EtgMultiplayerPlugin FxHost()
        {
            return EtgMultiplayerPlugin.FxEndpoint(false, 0, false);
        }

        private static EtgMultiplayerPlugin FxClient(int slot, bool robot)
        {
            return EtgMultiplayerPlugin.FxEndpoint(true, slot, robot);
        }

        private static void FxDown(EtgMultiplayerPlugin endpoint, int slot, int death)
        {
            endpoint.FxDown(slot, death);
        }

        private static void FxNearbyChests(out Chest target, out Chest other)
        {
            UnityEngine.Object.ResetRegistry();
            target = new Chest();
            other = new Chest();
            target.transform.position = new Vector3(10f, 3f, 0f);
            other.transform.position = new Vector3(10.5f, 3f, 0f);
        }

        private static void RunTargetRules()
        {
            EtgMultiplayerPlugin host;
            host = FxHost();
            FxDown(host, 1, 1); FxDown(host, 2, 1); FxDown(host, 3, 1);
            host.FxSetPeerPosition(1, new Vector2(10f, 0f));
            host.FxSetPeerPosition(2, new Vector2(5f, 0f));
            host.FxSetPeerPosition(3, new Vector2(-5f, 0f));
            Check(host.FxFindTarget(Vector2.zero) == 2, "actual nearest down target");

            host = FxHost();
            FxDown(host, 1, 1); FxDown(host, 2, 1); FxDown(host, 3, 1);
            host.FxSetPeerPosition(1, new Vector2(5f, 0f));
            host.FxSetPeerPosition(2, new Vector2(-5f, 0f));
            host.FxSetPeerPosition(3, new Vector2(50f, 0f));
            Check(host.FxFindTarget(Vector2.zero) == 1, "actual equidistant down target prefers lower slot");

            host = FxHost();
            FxDown(host, 1, 1); FxDown(host, 2, 1); FxDown(host, 3, 1);
            host.FxSetPeerPosition(1, new Vector2(10f, 0f));
            host.FxSetPeerPosition(2, new Vector2(1f, 0f));
            host.FxSetPeerFloor(2, 3);
            Check(host.FxFindTarget(Vector2.zero) == 1, "actual wrong-floor down slot excluded");

            host = FxHost();
            FxDown(host, 1, 1); FxDown(host, 3, 1);
            host.FxSetPeerPosition(1, new Vector2(10f, 0f));
            host.FxSetPeerStale(2, true);
            Check(host.FxFindTarget(Vector2.zero) == -1, "actual stale live pose still blocks one-living selection");

            host = FxHost();
            FxDown(host, 1, 1); FxDown(host, 2, 1); FxDown(host, 3, 1);
            host.FxDisconnectPeer(2);
            host.FxSetPeerPosition(1, new Vector2(10f, 0f));
            host.FxSetPeerPosition(3, new Vector2(20f, 0f));
            Check(host.FxFindTarget(Vector2.zero) == 1, "actual disconnected peer excluded");

            host = FxHost();
            FxDown(host, 0, 1); FxDown(host, 1, 1); FxDown(host, 2, 1); FxDown(host, 3, 1);
            Check(host.FxFindTarget(Vector2.zero) == -1, "actual full down party has no chest target");

            host = FxHost();
            FxDown(host, 1, 1);
            host.FxMarkChestAlive(1);
            Check(host.FxFindTarget(Vector2.zero) == -1, "actual living full party has no chest target");
        }

        private static void RunTeamWipeCommitted()
        {
            foreach (CoopRevivalKind kind in new CoopRevivalKind[] { CoopRevivalKind.Chest, CoopRevivalKind.ChestImmediate })
            {
                EtgMultiplayerPlugin host = FxHost();
                FxDown(host, 0, 1);
                FxDown(host, 1, 1);
                FxDown(host, 2, 1);
                FxDown(host, 3, 1);
                host.FxSetLifeCommitted(0, kind);
                Check(!host.FxTeamWiped(-1),
                    "actual committed chest owner is not a team wipe " + kind);
                Check(host.FxTeamWiped(0),
                    "actual falling committed owner still counts the other slots " + kind);
            }

            EtgMultiplayerPlugin ordinary = FxHost();
            FxDown(ordinary, 0, 1);
            FxDown(ordinary, 1, 1);
            FxDown(ordinary, 2, 1);
            FxDown(ordinary, 3, 1);
            ordinary.FxSetLifeCommitted(0, CoopRevivalKind.Ordinary);
            Check(ordinary.FxTeamWiped(-1),
                "actual uncommitted all-down party still wipes");
        }

        private static void RunHostExchange()
        {
            EtgMultiplayerPlugin host = FxHost();
            FxDown(host, 1, 1);
            FxDown(host, 2, 1);
            FxDown(host, 3, 1);
            host.FxDisconnectPeer(2);
            host.FxDisconnectPeer(3);
            Chest first = new Chest();
            first.transform.position = new Vector3(7f, 3f, 0f);
            IEnumerator delayed = host.FxExchange(first, true);
            Check(delayed.MoveNext() && delayed.Current is WaitForSeconds
                && ((WaitForSeconds)delayed.Current).seconds == 0.7f, "actual delayed exchange yields original 0.7");
            Check(host.FxLifeRevival(1) == CoopRevivalKind.Chest && !host.FxLifeDowned(1),
                "actual delayed exchange commits before delay");
            Check(AkSoundEngine.events.Count == 0, "actual delayed exchange has no pre-delay audio");
            Check(host.FxFindTarget(Vector2.zero) == -1, "actual committed chest target is immediately ineligible");
            int broadcasts = host.FxWorldPacketCount;
            Check(!delayed.MoveNext() && AkSoundEngine.events.Count == 2,
                "actual delayed exchange plays both sounds after delay");
            Chest second = new Chest();
            IEnumerator noSecond = host.FxExchange(second, false);
            Check(!noSecond.MoveNext() && host.FxWorldPacketCount == broadcasts,
                "actual second chest does not commit the consumed target");

            host = FxHost();
            FxDown(host, 1, 1);
            host.FxDisconnectPeer(2);
            host.FxDisconnectPeer(3);
            Chest immediate = new Chest();
            IEnumerator immediateRoutine = host.FxExchange(immediate, false);
            Check(!immediateRoutine.MoveNext() && host.FxLifeRevival(1) == CoopRevivalKind.ChestImmediate,
                "actual immediate exchange commits ChestImmediate");

            EtgMultiplayerPlugin client = FxClient(1, false);
            FxDown(client, 0, 1);
            Chest clientChest = new Chest();
            IEnumerator clientRoutine = client.FxExchange(clientChest, false);
            Check(!clientRoutine.MoveNext() && client.FxLifeDowned(0)
                && client.FxBuildLifePacket()[16 + EtgMultiplayerPlugin.FxCoopLifeRecordSize + 51] == (byte)CoopRevivalKind.Ordinary,
                "actual client exchange does not select or commit");

            host = FxHost();
            FxDown(host, 0, 1); FxDown(host, 1, 1); FxDown(host, 2, 1); FxDown(host, 3, 1);
            int fullBefore = host.FxWorldPacketCount;
            IEnumerator full = host.FxExchange(new Chest(), false);
            Check(!full.MoveNext() && host.FxWorldPacketCount == fullBefore
                && host.FxLifeDowned(0) && host.FxLifeDowned(1),
                "actual full down party exchange commits nothing");
        }

        private static void RunLifeWire()
        {
            EtgMultiplayerPlugin host = FxHost();
            FxDown(host, 1, 1); FxDown(host, 2, 1); FxDown(host, 3, 1);
            host.FxSetMode(true);
            byte[] modePacket = host.FxBuildLifePacket();
            Check(modePacket.Length == 16 + 4 * EtgMultiplayerPlugin.FxCoopLifeRecordSize
                && modePacket[4] == EtgMultiplayerPlugin.FxMsgCoopLife && modePacket[5] == 1
                && BitConverter.ToInt32(modePacket, 12) == host.FxHostFloor,
                "actual 0x60 mode header carries host floor");

            EtgMultiplayerPlugin wrongFloor = FxClient(2, false);
            wrongFloor.FxSetFloor(3);
            uint receivedBefore = wrongFloor.FxReceivedLifeRevision;
            bool chestModeBefore = wrongFloor.FxCoopChestMode;
            Chest.ResetForTest();
            wrongFloor.FxHandleLife(modePacket);
            Check(!wrongFloor.FxHasLifeState(1) && !wrongFloor.FxHasRevision
                && wrongFloor.FxReceivedLifeRevision == receivedBefore,
                "actual old-floor 0x60 rejects run life without advancing received revision");
            Check(wrongFloor.FxCoopChestMode == chestModeBefore && !wrongFloor.FxCoopChestMode
                && Chest.ToggleCount(true) == 0,
                "actual old-floor 0x60 leaves chest mode unchanged");

            EtgMultiplayerPlugin futureHost = FxHost();
            futureHost.FxSetHostFloor(3);
            for (int slot = 1; slot <= 3; slot++) futureHost.FxSetPeerFloor(slot, 3);
            FxDown(futureHost, 1, 1); FxDown(futureHost, 2, 1); FxDown(futureHost, 3, 1);
            futureHost.FxSetMode(true);
            byte[] futurePacket = futureHost.FxBuildLifePacket();
            Check(BitConverter.ToInt32(futurePacket, 12) == futureHost.FxHostFloor
                && futureHost.FxHostFloor == 3 && futurePacket[5] == 1,
                "actual host-generated future-floor 0x60 carries floor three and chest mode");
            EtgMultiplayerPlugin futureFloor = FxClient(2, false);
            Chest.ResetForTest();
            futureFloor.FxHandleLife(futurePacket);
            Check(futureFloor.FxHasLifeState(1) && futureFloor.FxLifeDowned(1)
                && futureFloor.FxHasRevision
                && futureFloor.FxReceivedLifeRevision == BitConverter.ToUInt32(futurePacket, 8),
                "actual future-floor 0x60 applies run life and received revision");
            Check(!futureFloor.FxCoopChestMode && Chest.ToggleCount(true) == 0,
                "actual future-floor 0x60 does not apply chest mode before reaching that floor");

            EtgMultiplayerPlugin sameFloor = FxClient(2, false);
            sameFloor.FxSetFloor(2);
            Chest.ResetForTest();
            sameFloor.FxHandleLife(modePacket);
            Check(sameFloor.FxCoopChestMode && Chest.ToggleCount(true) == 1,
                "actual same-floor 0x60 applies chest mode");

            EtgMultiplayerPlugin badFlags = FxClient(2, false);
            byte[] bad = (byte[])modePacket.Clone();
            bad[5] = 2;
            badFlags.FxHandleLife(bad);
            Check(!badFlags.FxHasRevision && !badFlags.FxHasLifeState(1), "actual 0x60 header five bool boundary");

            foreach (int floor in new int[] { -1, 65536 })
            {
                EtgMultiplayerPlugin badFloor = FxClient(2, false);
                byte[] packet = (byte[])modePacket.Clone();
                Array.Copy(BitConverter.GetBytes(floor), 0, packet, 12, 4);
                badFloor.FxHandleLife(packet);
                Check(!badFloor.FxHasRevision && !badFloor.FxHasLifeState(1),
                    "actual 0x60 chest floor boundary " + floor);
            }

            foreach (int floor in new int[] { 0, 65535 })
            {
                EtgMultiplayerPlugin edge = FxClient(2, false);
                edge.FxSetFloor(floor);
                byte[] packet = (byte[])modePacket.Clone();
                Array.Copy(BitConverter.GetBytes(floor), 0, packet, 12, 4);
                edge.FxHandleLife(packet);
                Check(edge.FxHasRevision && edge.FxHasLifeState(1),
                    "actual 0x60 accepted chest floor boundary " + floor);
            }

            EtgMultiplayerPlugin kindHost = FxHost();
            FxDown(kindHost, 1, 1);
            kindHost.FxDisconnectPeer(2); kindHost.FxDisconnectPeer(3);
            kindHost.FxCommit(1, CoopRevivalKind.Chest);
            byte[] chestPacket = kindHost.FxBuildLifePacket();
            Check(chestPacket[16 + EtgMultiplayerPlugin.FxCoopLifeRecordSize + 51] == (byte)CoopRevivalKind.Chest,
                "actual 0x60 byte51 encodes Chest kind");
            byte[] badKind = (byte[])chestPacket.Clone();
            badKind[16 + EtgMultiplayerPlugin.FxCoopLifeRecordSize + 51] = 6;
            EtgMultiplayerPlugin kindReceiver = FxClient(2, false);
            kindReceiver.FxHandleLife(badKind);
            Check(!kindReceiver.FxHasRevision, "actual 0x60 byte51 boundary rejects six");
        }

        private static void RunOwnerTail()
        {
            foreach (CoopRevivalKind kind in new CoopRevivalKind[] { CoopRevivalKind.Chest, CoopRevivalKind.ChestImmediate })
            foreach (bool robot in new bool[] { false, true })
            {
                EtgMultiplayerPlugin host = FxHost();
                FxDown(host, 1, 1);
                host.FxDisconnectPeer(2); host.FxDisconnectPeer(3);
                host.FxCommit(1, kind);
                byte[] packet = host.FxBuildLifePacket();
                EtgMultiplayerPlugin owner = FxClient(1, robot);
                FxDown(owner, 1, 1);
                owner.FxHandleLife(packet);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                IEnumerator routine = owner.FxChestRoutine();
                Check(owner.started.Count == 1 && routine != null && owner.FxNativeRestoreCalls == 0,
                    "actual owner starts chest wrapper " + kind);
                Check(packet[16 + EtgMultiplayerPlugin.FxCoopLifeRecordSize + 51] == (byte)kind,
                    "actual owner receives encoded kind " + kind);
                owner.FxApplyLocal();
                Check(owner.started.Count == 1 && owner.FxChestRevivingPlayer == player,
                    "actual duplicate owner receipt does not restart " + kind);
                if (routine == null) continue;
                if (kind == CoopRevivalKind.Chest)
                {
                    Check(routine.Current is WaitForSeconds
                        && ((WaitForSeconds)routine.Current).seconds == 0.7f
                        && player.resurrectionCalls == 0,
                        "actual delayed owner waits before native outer");
                    Check(routine.MoveNext() && player.resurrectionCalls == 1
                        && player.nativeOuterStarts == 1 && Equals(routine.Current, "fake-native-outer"),
                        "actual delayed owner starts native outer after delay");
                }
                else
                {
                    Check(player.resurrectionCalls == 1 && player.nativeOuterStarts == 1
                        && Equals(routine.Current, "fake-native-outer"),
                        "actual immediate owner starts native outer without delay");
                }
                Check(player.healthHaver.health == 0f && player.nativeFullHeal == 0
                    && player.specRigidbody.enabled && player.gameObject.activeSelf,
                    "actual native outer does not claim full tail early " + kind);
                Check(routine.MoveNext() && Equals(routine.Current, "fake-native-full-tail")
                    && player.nativeFullHeal == 1 && player.healthHaver.health == 6f
                    && player.healthHaver.Armor == (robot ? 6f : 0f),
                    "actual native full tail has chest six and robot six " + kind);
                Check(!routine.MoveNext() && owner.FxFullTailRestores == 1
                    && owner.FxOrdinaryRestores == 0 && owner.FxLastRestoreHeal == false
                    && owner.FxNativeRestoreCalls == 1 && player.nativeDisposals == 1,
                    "actual chest native tail avoids ordinary one two " + kind);
                Check(player.healthHaver.health == 6f && player.healthHaver.Armor == (robot ? 6f : 0f)
                    && player.healthHaver.IsVulnerable && player.deadFlagClears == 1
                    && owner.FxLocalLifePhase == EtgMultiplayerPlugin.FxLifePhaseRecovering,
                    "actual chest tail keeps full restoration and final invulnerability " + kind);
            }

            EtgMultiplayerPlugin ordinaryOwner = FxClient(1, false);
            FxDown(ordinaryOwner, 1, 1);
            ordinaryOwner.FxProvisionCommitted(1, CoopRevivalKind.Ordinary);
            ordinaryOwner.FxApplyLocal();
            Check(ordinaryOwner.FxOrdinaryRestores == 1 && ordinaryOwner.FxFullTailRestores == 0
                && ordinaryOwner.FxChestRoutine() == null,
                "actual ordinary revival remains one-HP passthrough");

            EtgMultiplayerPlugin cookieOwner = FxClient(2, false);
            FxDown(cookieOwner, 2, 1);
            cookieOwner.FxProvisionCommitted(2, CoopRevivalKind.FriendshipCookie);
            cookieOwner.FxApplyLocal();
            Check(cookieOwner.FxCookieStarts == 1 && cookieOwner.FxChestRoutine() == null,
                "actual cookie revival remains cookie passthrough");
        }

        private static void RunChestTransformAndCleanup()
        {
            EtgMultiplayerPlugin plugin = FxClient(1, false);
            Dungeon firstDungeon = GameManager.Instance.Dungeon;
            Chest chest = new Chest();
            plugin.FxChangeChest(chest, true);
            IEnumerator transform = plugin.FxTransformRoutine(chest);
            Check(transform != null && Equals(transform.Current, "fake-coop-transform-wait"),
                "actual coop transform starts its native stage");
            transform.MoveNext();
            Check(Equals(transform.Current, "fake-coop-transform-applied"),
                "actual coop transform reaches applied stage");
            Dungeon secondDungeon = new Dungeon();
            GameManager.Instance.Dungeon = secondDungeon;
            plugin.FxChangeChest(chest, false);
            Check(firstDungeon.stopped.Count == 1 && secondDungeon.stopped.Count == 0
                && chest.transformDisposals == 1 && plugin.FxTransformActive(chest),
                "actual coop transform cancels on original dungeon owner");

            EtgMultiplayerPlugin firstOwner = FxClient(1, false);
            FxDown(firstOwner, 1, 1);
            firstOwner.FxProvisionCommitted(1, CoopRevivalKind.ChestImmediate);
            firstOwner.FxApplyLocal();
            IEnumerator ownRoutine = firstOwner.FxChestRoutine();
            PlayerController firstPlayer = GameManager.Instance.PrimaryPlayer;
            EtgMultiplayerPlugin secondOwner = FxClient(2, false);
            FxDown(secondOwner, 2, 1);
            secondOwner.FxProvisionCommitted(2, CoopRevivalKind.ChestImmediate);
            secondOwner.FxApplyLocal();
            firstOwner.FxClearChest();
            Check(firstOwner.stopped.Count == 1 && firstOwner.stopped[0] == ownRoutine
                && secondOwner.stopped.Count == 0 && GameManager.Instance.PrimaryPlayer.nativeDisposals == 0
                && firstPlayer.healthHaver.IsVulnerable,
                "actual chest cleanup stops only its own revival and restores vulnerability");
        }

        private static void RunEnvironmentWire()
        {
            for (byte bits = 0; bits < 4; bits++)
            {
                UnityEngine.Object.ResetRegistry();
                EtgMultiplayerPlugin plugin = FxClient(1, false);
                byte[] packet = plugin.FxPublishState(100 + bits, EtgMultiplayerPlugin.FxEnvironmentMajor,
                    EtgMultiplayerPlugin.FxEnvironmentBroken, new Vector2(1f, 2f),
                    (bits & 1) != 0, (bits & 2) != 0);
                Check(packet != null && packet.Length == EtgMultiplayerPlugin.FxEnvironmentPacketSize
                    && packet[27] == bits, "actual environment wire bits " + bits);
            }

            for (byte bits = 0; bits < 4; bits++)
            {
                UnityEngine.Object.ResetRegistry();
                EtgMultiplayerPlugin client = FxClient(2, false);
                int id = 200 + bits;
                byte[] packet = EtgMultiplayerPlugin.FxEnvironmentPacket(id,
                    EtgMultiplayerPlugin.FxEnvironmentChest, EtgMultiplayerPlugin.FxEnvironmentOpened,
                    1, bits, Vector2.zero);
                client.FxHandleEnvironment(packet);
                Check(client.FxHasEnvironmentState(id)
                    && client.FxStateCoopChest(id) == ((bits & 1) != 0)
                    && client.FxStateChestRevival(id) == ((bits & 2) != 0),
                    "actual environment packet separates visual and revival " + bits);
            }

            EtgMultiplayerPlugin invalid = FxClient(2, false);
            invalid.FxHandleEnvironment(EtgMultiplayerPlugin.FxEnvironmentPacket(300,
                EtgMultiplayerPlugin.FxEnvironmentChest, EtgMultiplayerPlugin.FxEnvironmentOpened,
                1, 8, Vector2.zero));
            Check(!invalid.FxHasEnvironmentState(300), "actual environment packet rejects byte27 over seven");

            EtgMultiplayerPlugin host = FxHost();
            FxDown(host, 1, 1); FxDown(host, 2, 1); FxDown(host, 3, 1);
            host.FxSetMode(true);
            Chest broken = new Chest();
            EtgMultiplayerPlugin.CoopChestBrokenPrefix(broken);
            int brokenId = host.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentMajor, broken.majorBreakable);
            host.FxMarkChestAlive(0); host.FxMarkChestAlive(1);
            host.FxMarkChestAlive(2); host.FxMarkChestAlive(3);
            host.FxUpdateMode();
            Check(host.FxStateChestRevival(brokenId) && !host.FxStateCoopChest(brokenId)
                && !host.FxCoopChestMode, "actual broken prefix records host revival before eligibility clears");
            byte[] brokenWire = host.FxPublishExistingState(brokenId, EtgMultiplayerPlugin.FxEnvironmentBroken);
            Check(brokenWire != null && brokenWire[27] == 2,
                "actual RAT-style broken state carries revival without coop visual");

            EtgMultiplayerPlugin ordinaryHost = FxHost();
            FxDown(ordinaryHost, 1, 1);
            FxDown(ordinaryHost, 2, 1);
            FxDown(ordinaryHost, 3, 1);
            Chest ordinaryChest = new Chest();
            ordinaryChest.ChestIdentifier = Chest.SpecialChestIdentifier.NORMAL;
            ordinaryChest.IsOpen = true;
            Check(EtgMultiplayerPlugin.ChestOpenPrefix(ordinaryChest),
                "actual ordinary host Open saves eligibility in prefix");
            EtgMultiplayerPlugin.ChestOpenPostfix(ordinaryChest, GameManager.Instance.PrimaryPlayer);
            byte[] ordinaryWire = ordinaryHost.FxLastWorldPacket();
            Check(ordinaryWire != null && ordinaryWire[27] == 2,
                "actual ordinary open carries chest revival bit");

            EtgMultiplayerPlugin glitchHost = FxHost();
            FxDown(glitchHost, 1, 1);
            FxDown(glitchHost, 2, 1);
            FxDown(glitchHost, 3, 1);
            Chest glitchChest = new Chest { IsGlitched = true, IsOpen = true };
            glitchChest.ChestIdentifier = Chest.SpecialChestIdentifier.NORMAL;
            Check(EtgMultiplayerPlugin.ChestOpenPrefix(glitchChest),
                "actual glitch Open prefix does not suppress the host path");
            EtgMultiplayerPlugin.ChestOpenPostfix(glitchChest, GameManager.Instance.PrimaryPlayer);
            byte[] glitchWire = glitchHost.FxLastWorldPacket();
            Check(glitchWire != null && glitchWire[27] == 0,
                "actual glitch open excludes chest revival bit");

            EtgMultiplayerPlugin glitchClient = FxClient(1, false);
            Chest sharedGlitch = new Chest { IsGlitched = true };
            sharedGlitch.transform.position = new Vector3(12f, 3f, 0f);
            int sharedGlitchId = glitchClient.FxEnvironmentId(
                EtgMultiplayerPlugin.FxEnvironmentChest, sharedGlitch);
            Check(!EtgMultiplayerPlugin.ChestOpenPrefix(sharedGlitch)
                && glitchClient.FxEnvironmentRequestCount == 1
                && glitchClient.FxLastEnvironmentRequestKind == EtgMultiplayerPlugin.FxEnvironmentChest
                && glitchClient.FxLastEnvironmentRequestId == sharedGlitchId
                && glitchClient.FxLastEnvironmentRequestTarget == sharedGlitch,
                "actual guest glitch chest forwards its shared chest request");

            EtgMultiplayerPlugin ordinaryClient = FxClient(1, false);
            Chest sharedOrdinary = new Chest();
            sharedOrdinary.transform.position = new Vector3(14f, 3f, 0f);
            int sharedOrdinaryId = ordinaryClient.FxEnvironmentId(
                EtgMultiplayerPlugin.FxEnvironmentChest, sharedOrdinary);
            Check(!EtgMultiplayerPlugin.ChestOpenPrefix(sharedOrdinary)
                && ordinaryClient.FxEnvironmentRequestCount == 1
                && ordinaryClient.FxLastEnvironmentRequestKind == EtgMultiplayerPlugin.FxEnvironmentChest
                && ordinaryClient.FxLastEnvironmentRequestId == sharedOrdinaryId
                && ordinaryClient.FxLastEnvironmentRequestTarget == sharedOrdinary,
                "actual guest ordinary chest forwards its shared chest request");

            EtgMultiplayerPlugin carriedClient = FxClient(1, false);
            Chest carriedGlitch = new Chest { IsGlitched = true };
            carriedGlitch.transform.position = new Vector3(16f, 3f, 0f);
            int carriedGlitchId = carriedClient.FxEnvironmentId(
                EtgMultiplayerPlugin.FxEnvironmentChest, carriedGlitch);
            carriedClient.FxSeedEnvironmentState(carriedGlitchId, EtgMultiplayerPlugin.FxEnvironmentChest,
                1, carriedGlitch.transform.position, false, false);
            carriedClient.FxSetEnvironmentStatus(carriedGlitchId, 7);
            Check(!EtgMultiplayerPlugin.ChestOpenPrefix(carriedGlitch)
                && carriedClient.FxEnvironmentRequestCount == 0,
                "actual guest carried source chest does not forward a shared chest request");
        }

        private static void RunEnvironmentReplayAndIdentity()
        {
            UnityEngine.Object.ResetRegistry();
            EtgMultiplayerPlugin client = FxClient(1, false);
            client.FxSetMode(true);
            client.FxSetMode(false);
            Chest chest = new Chest();
            chest.transform.position = new Vector3(4f, 4f, 0f);
            int id = client.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentChest, chest);
            byte[] opened = EtgMultiplayerPlugin.FxEnvironmentPacket(id,
                EtgMultiplayerPlugin.FxEnvironmentChest, EtgMultiplayerPlugin.FxEnvironmentOpened,
                1, 1, chest.transform.position);
            client.FxHandleEnvironment(opened);
            Check(!chest.IsOpen && client.FxDeferred(id) && client.FxTransformActive(chest),
                "actual prior coop-open packet transforms exact chest before open");
            IEnumerator transform = client.FxTransformRoutine(chest);
            transform.MoveNext();
            Check(client.FxTransformActive(chest) && !chest.IsOpen,
                "actual prior coop-open remains deferred during transform");
            transform.MoveNext();
            Check(!client.FxTransformActive(chest), "actual prior coop-open transform completes");
            Check(client.FxTryReplayChest(id, chest.transform.position) && chest.IsOpen,
                "actual prior coop-open replays after transform");

            UnityEngine.Object.ResetRegistry();
            client = FxClient(1, false);
            client.FxSetMode(true);
            client.FxSetMode(false);
            Chest majorChest = new Chest();
            MajorBreakable major = majorChest.majorBreakable;
            majorChest.transform.position = new Vector3(6f, 4f, 0f);
            major.transform.position = majorChest.transform.position;
            int majorId = client.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentMajor, major);
            client.FxRegisterEnvironmentTarget(majorId, major);
            byte[] immediateBreak = EtgMultiplayerPlugin.FxEnvironmentPacket(majorId,
                EtgMultiplayerPlugin.FxEnvironmentMajor, EtgMultiplayerPlugin.FxEnvironmentBroken,
                1, 2, major.transform.position);
            client.FxHandleEnvironment(immediateBreak);
            Check(major.breakCalls == 1 && major.lastReplayFlag && major.lastReplayGameType == GameManager.GameType.COOP_2_PLAYER,
                "actual major break with revival bit uses coop original path");

            UnityEngine.Object.ResetRegistry();
            client = FxClient(1, false);
            client.FxSetMode(true);
            client.FxSetMode(false);
            majorChest = new Chest();
            major = majorChest.majorBreakable;
            majorChest.transform.position = new Vector3(8f, 4f, 0f);
            major.transform.position = majorChest.transform.position;
            majorId = client.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentMajor, major);
            client.FxRegisterEnvironmentTarget(majorId, major);
            byte[] transformedBreak = EtgMultiplayerPlugin.FxEnvironmentPacket(majorId,
                EtgMultiplayerPlugin.FxEnvironmentMajor, EtgMultiplayerPlugin.FxEnvironmentBroken,
                1, 3, major.transform.position);
            client.FxHandleEnvironment(transformedBreak);
            Check(major.breakCalls == 0 && client.FxTransformActive(majorChest),
                "actual prior coop-major transforms before break");
            IEnumerator majorTransform = client.FxTransformRoutine(majorChest);
            majorTransform.MoveNext();
            majorTransform.MoveNext();
            client.FxResetReplayBudget();
            client.FxHandleEnvironment(EtgMultiplayerPlugin.FxEnvironmentPacket(majorId,
                EtgMultiplayerPlugin.FxEnvironmentMajor, EtgMultiplayerPlugin.FxEnvironmentBroken,
                2, 3, major.transform.position));
            Check(major.breakCalls == 1 && major.lastReplayFlag && !client.FxTransformActive(majorChest),
                "actual prior coop-major breaks after exact transform");

            EtgMultiplayerPlugin opener = FxHost();
            Chest target;
            Chest other;
            FxNearbyChests(out target, out other);
            int targetId = opener.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentChest, target);
            Check(!opener.FxOpenChest(targetId + 1, target.transform.position) && !target.IsOpen,
                "actual chest open does not use a nearby fallback");
            Check(opener.FxOpenChest(targetId, target.transform.position) && target.IsOpen,
                "actual chest open resolves the exact chest id");

            opener = FxHost();
            FxNearbyChests(out target, out other);
            targetId = opener.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentChest, target);
            opener.FxSeedEnvironmentState(targetId, EtgMultiplayerPlugin.FxEnvironmentChest, 1,
                target.transform.position, false, false);
            Check(!opener.FxTryReplayChest(targetId + 1, target.transform.position) && !target.IsOpen,
                "actual chest replay does not use a nearby fallback");
            Check(opener.FxTryReplayChest(targetId, target.transform.position) && target.IsOpen,
                "actual chest replay resolves the exact chest id");

            AkSoundEngine.events.Clear();
            EtgMultiplayerPlugin chestReceiver = FxClient(1, false);
            FxNearbyChests(out target, out other);
            targetId = chestReceiver.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentChest, target);
            chestReceiver.FxSeedEnvironmentState(targetId, EtgMultiplayerPlugin.FxEnvironmentChest, 1,
                target.transform.position, false, true);
            Check(chestReceiver.FxTryReplayChest(targetId, target.transform.position) && target.IsOpen
                && target.started.Count == 1 && target.started[0].Current is WaitForSeconds
                && AkSoundEngine.events.Count == 0,
                "actual client chest revival replay waits without pre-audio");
            Check(!target.started[0].MoveNext() && AkSoundEngine.events.Count == 2,
                "actual client chest revival replay plays original two sounds");

            opener = FxHost();
            Chest frozenChest = new Chest();
            frozenChest.transform.position = new Vector3(12f, 5f, 0f);
            frozenChest.majorBreakable.transform.position = frozenChest.transform.position;
            opener.FxFreeze(EtgMultiplayerPlugin.FxEnvironmentChest, frozenChest);
            opener.FxFreeze(EtgMultiplayerPlugin.FxEnvironmentMajor, frozenChest.majorBreakable);
            int chestId = opener.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentChest, frozenChest);
            int frozenMajorId = opener.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentMajor, frozenChest.majorBreakable);
            Vector2 oldChestPosition = frozenChest.transform.position;
            Vector2 oldMajorPosition = frozenChest.majorBreakable.transform.position;
            frozenChest.transform.position = new Vector3(15.25f, 5.75f, 0f);
            frozenChest.majorBreakable.transform.position = new Vector3(17.5f, 8.25f, 0f);
            Check(opener.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentChest, frozenChest) == chestId
                && opener.FxEnvironmentId(EtgMultiplayerPlugin.FxEnvironmentMajor, frozenChest.majorBreakable) == frozenMajorId,
                "actual frozen chest and major identities survive pose shift");
            Check(opener.FxComputeId(EtgMultiplayerPlugin.FxEnvironmentChest, frozenChest) != chestId
                || oldChestPosition == (Vector2)frozenChest.transform.position,
                "actual chest identity is not recomputed from pose");
            Check(opener.FxComputeId(EtgMultiplayerPlugin.FxEnvironmentMajor, frozenChest.majorBreakable) != frozenMajorId
                || oldMajorPosition == (Vector2)frozenChest.majorBreakable.transform.position,
                "actual major identity is not recomputed from pose");
        }

        private static void RunVitalsCompletion()
        {
            foreach (CoopRevivalKind kind in new CoopRevivalKind[] { CoopRevivalKind.Chest, CoopRevivalKind.ChestImmediate })
            {
                EtgMultiplayerPlugin host = FxHost();
                FxDown(host, 1, 1);
                host.FxDisconnectPeer(2); host.FxDisconnectPeer(3);
                host.FxCommit(1, kind);
                host.FxSetCommittedPublished(1);
                host.FxAcceptVitalsState(1, 1, 1, 2);
                Check(host.FxLifeRevival(1) == kind && host.FxLifePhase(1) == EtgMultiplayerPlugin.FxLifePhaseReviveCommitted,
                    "actual down vitals does not complete chest " + kind);
                host.FxAcceptVitalsState(1, 1, 0, 3);
                Check(host.FxLifeRevival(1) == CoopRevivalKind.Ordinary
                    && host.FxLifePhase(1) == EtgMultiplayerPlugin.FxLifePhaseAlive,
                    "actual up vitals reaches Alive " + kind);
            }
        }

        private static void RunStaticSourceChecks(string sourceDirectory)
        {
            string path = Path.Combine(sourceDirectory, "EtgMultiplayerEnvironment.cs");
            string text = File.ReadAllText(path);
            int start = text.IndexOf("private void ClearEnvironmentState()", StringComparison.Ordinal);
            if (start < 0) throw new InvalidOperationException("ClearEnvironmentState source missing");
            string body = text.Substring(start);
            int restoreChest = body.IndexOf(
                "if (chestRevival != null) RestoreCoopPlayer(chestRevivingPlayer.healthHaver.IsDead);",
                StringComparison.Ordinal);
            int modeOff = body.IndexOf("coopChestMode = false;", StringComparison.Ordinal);
            int stopOwner = body.IndexOf("transform.owner.StopCoroutine(transform.routine);", StringComparison.Ordinal);
            int unbecome = body.IndexOf("NativeChestTransform.Invoke(entry.Key, new object[] { true })", StringComparison.Ordinal);
            int clearMap = body.IndexOf("coopChestTransforms.Clear();", StringComparison.Ordinal);
            int clearStates = body.IndexOf("environmentStates.Clear();", StringComparison.Ordinal);
            Check(body.IndexOf("NativeCoopChestMode.SetValue(null, false);", StringComparison.Ordinal) >= 0,
                "static ClearEnvironmentState clears native coop static");
            Check(restoreChest >= 0 && modeOff > restoreChest && stopOwner > modeOff
                && unbecome > stopOwner && clearMap > unbecome && clearStates > clearMap,
                "static ClearEnvironmentState chest cleanup order");
            Console.WriteLine("STATIC_BINDINGS clearEnvironmentSource=true clearExecution=false");
        }

        private static void RunAdaptersAndNative(string assemblyPath)
        {
            Check(WireProtocol.Revision == 255, "actual protocol revision");
            Check((byte)CoopRevivalKind.Chest == 3 && (byte)CoopRevivalKind.ChestImmediate == 4,
                "actual chest revival enum values");

            EtgMultiplayerPlugin plugin = FxHost();
            GameManager gm = GameManager.Instance;
            plugin.FxSetSession(true);
            plugin.FxSetClient(false);
            plugin.FxSetMode(true);
            gm.CurrentGameType = GameManager.GameType.SINGLE_PLAYER;
            Check(EtgMultiplayerPlugin.CoopChestInitializationGameType(gm) == GameManager.GameType.COOP_2_PLAYER,
                "actual initialization game type adapter");
            Check(EtgMultiplayerPlugin.CoopChestGameType(gm) == GameManager.GameType.COOP_2_PLAYER,
                "actual host game type adapter");
            Check(EtgMultiplayerPlugin.CoopChestLivingPlayers(gm) == 1,
                "actual living player adapter");
            Check(EtgMultiplayerPlugin.CoopChestGlitchPartner(gm, gm.PrimaryPlayer) == gm.PrimaryPlayer,
                "actual glitch partner adapter");
            gm.PrimaryPlayer.IsGhost = true;
            Check(EtgMultiplayerPlugin.CoopChestGlitchGhost(gm.PrimaryPlayer),
                "actual glitch ghost adapter");
            plugin.FxSetClient(true);
            plugin.FxSetReplayBreak(true);
            Check(EtgMultiplayerPlugin.CoopChestGameType(gm) == GameManager.GameType.COOP_2_PLAYER,
                "actual replay game type adapter");
            plugin.FxSetSession(false);
            gm.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
            gm.NumberOfLivingPlayers = 2;
            gm.SecondaryPlayer = new PlayerController { IsGhost = true };
            Check(EtgMultiplayerPlugin.CoopChestInitializationGameType(gm) == GameManager.GameType.COOP_2_PLAYER,
                "actual offline initialization passthrough");
            Check(EtgMultiplayerPlugin.CoopChestGameType(gm) == GameManager.GameType.COOP_2_PLAYER,
                "actual offline game type passthrough");
            Check(EtgMultiplayerPlugin.CoopChestLivingPlayers(gm) == 2,
                "actual offline living passthrough");
            Check(EtgMultiplayerPlugin.CoopChestGlitchPartner(gm, gm.PrimaryPlayer) == gm.SecondaryPlayer,
                "actual offline glitch partner passthrough");
            Check(EtgMultiplayerPlugin.CoopChestGlitchGhost(gm.SecondaryPlayer),
                "actual offline glitch ghost passthrough");

            NativeMetadata(assemblyPath);
        }

        private static void NativeMetadata(string assemblyPath)
        {
            int coopCalls = 0;
            int startCalls = 0;
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath))
            {
                TypeDefinition chest = null;
                TypeDefinition player = null;
                foreach (TypeDefinition type in assembly.MainModule.Types)
                {
                    if (type.Name == "Chest") chest = type;
                    if (type.Name == "PlayerController") player = type;
                }
                if (chest == null || player == null) throw new InvalidOperationException("native types");
                int clearIndex;
                coopCalls += RewriteChestMethod(chest, "Initialize", out clearIndex);
                Check(clearIndex == 7, "actual Initialize clears native coop static at index seven");
                coopCalls += RewriteChestMethod(chest, "OnBroken", out clearIndex);
                coopCalls += RewriteChestMethod(chest, "Open", out clearIndex);
                startCalls += RewriteResurrection(player);
            }
            nativeChestCallSites = coopCalls + startCalls;
            Check(coopCalls == 8 && startCalls == 1 && nativeChestCallSites == 9,
                "actual Cecil chest call-site count");
            Console.WriteLine("NATIVE_BINDINGS coop=" + coopCalls + " startCoroutine=" + startCalls
                + " total=" + nativeChestCallSites);
        }

        private static int RewriteChestMethod(TypeDefinition chest, string name, out int clearIndex)
        {
            MethodDefinition method = null;
            foreach (MethodDefinition candidate in chest.Methods)
                if (candidate.Name == name) method = candidate;
            if (method == null) throw new InvalidOperationException("native chest method " + name);
            List<CodeInstruction> input = NativeInstructions(method);
            MethodInfo gameType = AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType");
            MethodInfo living = AccessTools.PropertyGetter(typeof(GameManager), "NumberOfLivingPlayers");
            MethodInfo other = AccessTools.Method(typeof(GameManager), "GetOtherPlayer");
            FieldInfo ghost = AccessTools.Field(typeof(PlayerController), "IsGhost");
            FieldInfo coopMode = AccessTools.Field(typeof(Chest), "m_IsCoopMode");
            int gameTypes = 0, livingPlayers = 0, otherPlayers = 0, ghostFields = 0, ghostIndex = -1;
            clearIndex = -1;
            for (int i = 0; i < input.Count; i++)
            {
                if (input[i].Calls(gameType)) gameTypes++;
                if (input[i].Calls(living)) livingPlayers++;
                if (input[i].Calls(other)) otherPlayers++;
                if (input[i].opcode == OpCodes.Ldfld && Equals(input[i].operand, ghost))
                {
                    ghostFields++;
                    if (ghostIndex < 0) ghostIndex = i;
                }
                if (input[i].opcode == OpCodes.Stsfld && Equals(input[i].operand, coopMode)) clearIndex = i;
            }
            if (name == "Initialize")
                Check(gameTypes == 1 && livingPlayers == 0 && otherPlayers == 0 && ghostFields == 0,
                    "actual Initialize cooperative metadata shape");
            if (name == "OnBroken")
                Check(gameTypes == 1 && livingPlayers == 1 && otherPlayers == 0 && ghostFields == 0,
                    "actual OnBroken cooperative metadata shape");
            if (name == "Open")
            {
                Check(gameTypes == 2 && livingPlayers == 1 && otherPlayers == 1 && ghostFields == 1,
                    "actual Open cooperative metadata shape including one IsGhost field");
                Check(ghostIndex == 38, "actual Open IsGhost field index");
            }
            MethodBase original = typeof(NativeOriginal).GetMethod(name);
            List<CodeInstruction> output = new List<CodeInstruction>(
                EtgMultiplayerPlugin.CoopChestTranspiler(input, original));
            Check(NativeLabelsMatch(input, output), "actual transpiler preserves instruction labels " + name);
            int rewritten = 0;
            int remaining = 0;
            int ghostRemaining = 0;
            for (int i = 0; i < output.Count; i++)
            {
                if (output[i].Calls(gameType) || output[i].Calls(living) || output[i].Calls(other)) remaining++;
                if (output[i].opcode == OpCodes.Ldfld && Equals(output[i].operand, ghost)) ghostRemaining++;
                if (output[i].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopChestInitializationGameType"))
                    || output[i].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopChestGameType"))
                    || output[i].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopChestLivingPlayers"))
                    || output[i].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopChestGlitchPartner"))
                    || output[i].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopChestGlitchGhost"))) rewritten++;
            }
            Check(remaining == 0 && ghostRemaining == 0 && rewritten > 0, "actual transpiler rewrites " + name);
            return rewritten;
        }

        private static int RewriteResurrection(TypeDefinition player)
        {
            MethodDefinition method = null;
            foreach (MethodDefinition candidate in player.Methods)
                if (candidate.Name == "ResurrectFromChest") method = candidate;
            if (method == null) throw new InvalidOperationException("native resurrect method");
            List<CodeInstruction> input = NativeInstructions(method);
            List<CodeInstruction> output = new List<CodeInstruction>(
                EtgMultiplayerPlugin.ChestResurrectionTranspiler(input));
            Check(NativeLabelsMatch(input, output), "actual resurrection transpiler preserves instruction labels");
            MethodInfo start = AccessTools.Method(typeof(MonoBehaviour), "StartCoroutine", new Type[] { typeof(IEnumerator) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "StartChestNativeRevival");
            int rewritten = 0;
            int remaining = 0;
            int coopIndex = -1, startIndex = -1;
            for (int i = 0; i < method.Body.Instructions.Count; i++)
            {
                Mono.Cecil.Cil.Instruction instruction = method.Body.Instructions[i];
                Mono.Cecil.MethodReference call = instruction.Operand as Mono.Cecil.MethodReference;
                if (call == null) continue;
                if (call.Name == "CoopResurrectInternal") coopIndex = i;
                if (call.Name == "StartCoroutine") startIndex = i;
            }
            Check(coopIndex == 116 && startIndex == 117,
                "actual resurrection factory and start call indices");
            for (int i = 0; i < output.Count; i++)
            {
                if (output[i].Calls(start)) remaining++;
                if (output[i].Calls(replacement)) rewritten++;
            }
            Check(remaining == 0 && rewritten == 1, "actual resurrection transpiler rewrites one call");
            return rewritten;
        }

        private static List<CodeInstruction> NativeInstructions(MethodDefinition method)
        {
            List<CodeInstruction> result = new List<CodeInstruction>();
            List<Mono.Cecil.Cil.Instruction> source =
                new List<Mono.Cecil.Cil.Instruction>(method.Body.Instructions);
            Dictionary<Mono.Cecil.Cil.Instruction, Label> labels =
                new Dictionary<Mono.Cecil.Cil.Instruction, Label>();
            foreach (Mono.Cecil.Cil.Instruction instruction in source)
                labels[instruction] = NextNativeLabel();
            foreach (Mono.Cecil.Cil.Instruction instruction in source)
            {
                object operand = instruction.Operand;
                Mono.Cecil.MethodReference call = instruction.Operand as Mono.Cecil.MethodReference;
                if (call != null)
                {
                    MethodInfo mapped = NativeMethod(call);
                    if (mapped != null) operand = mapped;
                }
                Mono.Cecil.FieldReference field = instruction.Operand as Mono.Cecil.FieldReference;
                if (field != null)
                {
                    FieldInfo mapped = NativeField(field);
                    if (mapped != null) operand = mapped;
                }
                Mono.Cecil.TypeReference tokenType = instruction.Operand as Mono.Cecil.TypeReference;
                if (tokenType != null && tokenType.FullName == "ChestBrokenImprovementItem")
                    operand = typeof(ChestBrokenImprovementItem);
                Mono.Cecil.Cil.Instruction target = instruction.Operand as Mono.Cecil.Cil.Instruction;
                Label targetLabel;
                if (target != null && labels.TryGetValue(target, out targetLabel)) operand = targetLabel;
                Mono.Cecil.Cil.Instruction[] targets = instruction.Operand as Mono.Cecil.Cil.Instruction[];
                if (targets != null)
                {
                    Label[] mapped = new Label[targets.Length];
                    for (int i = 0; i < targets.Length; i++)
                    {
                        Label mappedLabel;
                        mapped[i] = labels.TryGetValue(targets[i], out mappedLabel) ? mappedLabel : NextNativeLabel();
                    }
                    operand = mapped;
                }
                CodeInstruction instructionOutput = new CodeInstruction(NativeOpcode(instruction.OpCode), operand);
                instructionOutput.labels.Add(labels[instruction]);
                result.Add(instructionOutput);
            }
            return result;
        }

        private static Label NextNativeLabel()
        {
            return NativeLabelGenerator.DefineLabel();
        }

        private static bool NativeLabelsMatch(List<CodeInstruction> input, List<CodeInstruction> output)
        {
            int cursor = 0;
            for (int index = 0; index < input.Count; index++)
            {
                if (cursor >= output.Count) return false;
                CodeInstruction original = input[index];
                CodeInstruction entry = output[cursor];
                if (original.labels.Count != entry.labels.Count) return false;
                for (int label = 0; label < original.labels.Count; label++)
                    if (!original.labels[label].Equals(entry.labels[label])) return false;
                int inserted = 0;
                if (entry.opcode == OpCodes.Ldarg_0 && cursor + 1 < output.Count)
                {
                    MethodInfo next = output[cursor + 1].operand as MethodInfo;
                    if (next != null && next.DeclaringType == typeof(EtgMultiplayerPlugin)
                        && next.Name == "ShouldSkipReplayedChestRewards")
                    {
                        if (original.opcode != OpCodes.Ldtoken || cursor + 3 >= output.Count
                            || output[cursor + 2].opcode != OpCodes.Brtrue) return false;
                        Label target = (Label)output[cursor + 2].operand;
                        if (!input.Exists(delegate(CodeInstruction instruction) { return instruction.labels.Contains(target); }))
                            return false;
                        inserted = 3;
                    }
                    else if (next != null && next.DeclaringType == typeof(EtgMultiplayerPlugin)
                        && next.Name == "CoopChestGameType")
                    {
                        if (!original.Calls(AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType")))
                            return false;
                        inserted = 1;
                    }
                }
                for (int offset = 1; offset <= inserted; offset++)
                    if (output[cursor + offset].labels.Count != 0) return false;
                CodeInstruction retained = output[cursor + inserted];
                if (retained.opcode != original.opcode || !Equals(retained.operand, original.operand))
                {
                    MethodInfo adapter = retained.operand as MethodInfo;
                    if (retained.opcode != OpCodes.Call || adapter == null
                        || adapter.DeclaringType != typeof(EtgMultiplayerPlugin)) return false;
                    string expected = null;
                    MethodInfo call = original.operand as MethodInfo;
                    if (call != null && call.DeclaringType == typeof(GameManager))
                    {
                        if (call.Name == "get_CurrentGameType") expected = inserted == 1
                            ? "CoopChestGameType" : "CoopChestInitializationGameType";
                        if (call.Name == "get_NumberOfLivingPlayers") expected = "CoopChestLivingPlayers";
                        if (call.Name == "GetOtherPlayer") expected = "CoopChestGlitchPartner";
                    }
                    if (original.opcode == OpCodes.Ldfld
                        && Equals(original.operand, AccessTools.Field(typeof(PlayerController), "IsGhost")))
                        expected = "CoopChestGlitchGhost";
                    if (call != null && call.DeclaringType == typeof(MonoBehaviour) && call.Name == "StartCoroutine")
                        expected = "StartChestNativeRevival";
                    if (adapter.Name != expected) return false;
                }
                cursor += inserted + 1;
                if (original.opcode == OpCodes.Ldsfld
                    && Equals(original.operand, AccessTools.Field(typeof(Chest), "m_IsCoopMode")))
                {
                    if (cursor + 1 >= output.Count || output[cursor].opcode != OpCodes.Ldarg_0
                        || !output[cursor + 1].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopChestModeForChest"))
                        || output[cursor].labels.Count != 0 || output[cursor + 1].labels.Count != 0) return false;
                    cursor += 2;
                }
            }
            return cursor == output.Count;
        }

        private static Dictionary<int, OpCode> BuildEmitOpcodes()
        {
            Dictionary<int, OpCode> result = new Dictionary<int, OpCode>();
            foreach (FieldInfo field in typeof(EmitOpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                OpCode opcode = (OpCode)field.GetValue(null);
                if (!result.ContainsKey(opcode.Value)) result[opcode.Value] = opcode;
            }
            return result;
        }

        private static MethodInfo NativeMethod(Mono.Cecil.MethodReference call)
        {
            string owner = call.DeclaringType.FullName;
            if (owner == "GameManager" && call.Name == "get_CurrentGameType")
                return AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType");
            if (owner == "GameManager" && call.Name == "get_NumberOfLivingPlayers")
                return AccessTools.PropertyGetter(typeof(GameManager), "NumberOfLivingPlayers");
            if (owner == "GameManager" && call.Name == "GetOtherPlayer")
                return AccessTools.Method(typeof(GameManager), "GetOtherPlayer");
            if (owner == "GameManager" && call.Name == "get_AllPlayers")
                return AccessTools.PropertyGetter(typeof(GameManager), "AllPlayers");
            if (owner == "Chest" && call.Name == "GiveCoopPartnerBack")
                return AccessTools.Method(typeof(Chest), "GiveCoopPartnerBack", new Type[] { typeof(bool) });
            if (owner == "System.Type" && call.Name == "GetTypeFromHandle")
                return AccessTools.Method(typeof(Type), "GetTypeFromHandle");
            if (owner == "PassiveItem" && call.Name == "IsFlagSetAtAll")
                return AccessTools.Method(typeof(PassiveItem), "IsFlagSetAtAll", new Type[] { typeof(Type) });
            if (owner == "UnityEngine.MonoBehaviour" && call.Name == "StartCoroutine")
                return AccessTools.Method(typeof(MonoBehaviour), "StartCoroutine", new Type[] { typeof(IEnumerator) });
            return null;
        }

        private static FieldInfo NativeField(Mono.Cecil.FieldReference field)
        {
            if (field.DeclaringType.FullName == "PlayerController" && field.Name == "IsGhost")
                return AccessTools.Field(typeof(PlayerController), "IsGhost");
            if (field.DeclaringType.FullName == "PlayerController" && field.Name == "OnChestBroken")
                return AccessTools.Field(typeof(PlayerController), "OnChestBroken");
            if (field.DeclaringType.FullName == "Chest" && field.Name == "m_IsCoopMode")
                return AccessTools.Field(typeof(Chest), "m_IsCoopMode");
            return null;
        }

        private static OpCode NativeOpcode(Mono.Cecil.Cil.OpCode opcode)
        {
            OpCode result;
            if (!EmitOpcodesByValue.TryGetValue(opcode.Value, out result))
                throw new InvalidOperationException("native opcode has no Emit equivalent: " + opcode.Name);
            return result;
        }

        private static void RunTests(string assemblyPath, string sourceDirectory)
        {
            EtgMultiplayerPlugin.FxResetWorld();
            RunTargetRules();
            EtgMultiplayerPlugin.FxResetWorld();
            RunTeamWipeCommitted();
            EtgMultiplayerPlugin.FxResetWorld();
            RunHostExchange();
            EtgMultiplayerPlugin.FxResetWorld();
            RunLifeWire();
            EtgMultiplayerPlugin.FxResetWorld();
            RunOwnerTail();
            EtgMultiplayerPlugin.FxResetWorld();
            RunChestTransformAndCleanup();
            EtgMultiplayerPlugin.FxResetWorld();
            RunEnvironmentWire();
            EtgMultiplayerPlugin.FxResetWorld();
            RunEnvironmentReplayAndIdentity();
            EtgMultiplayerPlugin.FxResetWorld();
            RunVitalsCompletion();
            EtgMultiplayerPlugin.FxResetWorld();
            RunStaticSourceChecks(sourceDirectory);
            EtgMultiplayerPlugin.FxResetWorld();
            RunAdaptersAndNative(assemblyPath);
        }

        public static int Main(string[] arguments)
        {
            try
            {
                if (arguments == null || arguments.Length < 2) throw new ArgumentException("assembly path and source directory");
                RunTests(arguments[0], arguments[1]);
            }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine("FAIL harness " + error.GetType().Name + " " + error.Message);
            }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false nativeChestCallSites=" + nativeChestCallSites
                + " coopLifeRecordBytes=" + EtgMultiplayerPlugin.FxCoopLifeRecordSize + " environmentPacketBytes=" + 40
                + " nativeChestCallSitesIncludingResurrection=" + nativeChestCallSites);
            return failures == 0 ? 0 : 1;
        }
    }
}
