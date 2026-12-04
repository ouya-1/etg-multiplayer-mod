using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using Mono.Cecil;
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
        public static void ResetRegistry() { all.Clear(); }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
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
        public void SetActive(bool value) { activeSelf = value; }
    }

    public sealed class Coroutine : Object { }

    public class MonoBehaviour : Component
    {
        public readonly List<IEnumerator> started = new List<IEnumerator>();
        public readonly List<IEnumerator> stopped = new List<IEnumerator>();
        public int stopCalls;
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            started.Add(routine);
            routine.MoveNext();
            return new Coroutine();
        }
        public void StopCoroutine(IEnumerator routine)
        {
            stopCalls++;
            stopped.Add(routine);
        }
    }

    public sealed class WaitForSeconds
    {
        public readonly float seconds;
        public WaitForSeconds(float value) { seconds = value; }
    }

    public struct Vector2
    {
        public float x;
        public float y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 left, Vector2 right)
        { return new Vector2(left.x - right.x, left.y - right.y); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }

    public struct Vector3
    {
        public float x;
        public float y;
        public float z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }

    public struct Color
    {
        public float r;
        public float g;
        public float b;
        public float a;
        public Color(float red, float green, float blue, float alpha)
        {
            r = red;
            g = green;
            b = blue;
            a = alpha;
        }
    }

    public static class Time
    {
        public static float unscaledTime = 10f;
    }

    public static class Mathf
    {
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Min(float left, float right) { return Math.Min(left, right); }
    }
}

public enum PlayerInputState { NoInput, AllInput }
public enum ColliderType { HitBox }

public sealed class HealthHaver : Component
{
    public float health = 6f;
    public float maximum = 6f;
    public float Armor;
    public bool IsVulnerable = true;
    public bool IsDead { get { return health <= 0f && Armor <= 0f; } }
    public void FullHeal() { health = maximum; }
}

public sealed class SpeculativeRigidbody : Component
{
    public bool enabled = true;
    public Vector2 GetUnitCenter(ColliderType type) { return transform.position; }
    public void Reinitialize() { }
}

public sealed class PlayerSpriteRenderer
{
    public bool enabled = true;
}

public sealed class PlayerSprite
{
    public readonly PlayerSpriteRenderer renderer = new PlayerSpriteRenderer();
}

public sealed class MockSpriteAnimator : Component
{
    public string played;
    public void Play(string clip) { played = clip; }
}

public class PlayerController : MonoBehaviour
{
    public readonly HealthHaver healthHaver;
    public readonly SpeculativeRigidbody specRigidbody;
    public readonly PlayerSprite sprite = new PlayerSprite();
    public readonly MockSpriteAnimator spriteAnimator;
    public readonly HashSet<string> inputs = new HashSet<string>();
    public bool ForceZeroHealthState;
    public bool IsCurrentlyCoopReviving;
    public int resurrectionCalls;
    public int nativeOuterStarts;
    public int nativeFullHeal;
    public int nativeDisposals;
    public int deadFlagClears;
    public PlayerController nativeOther;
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

    public void SetInputOverride(string reason) { inputs.Add(reason); }
    public void ClearInputOverride(string reason) { inputs.Remove(reason); }
    public bool HasInputOverride(string reason) { return inputs.Contains(reason); }

    public void ClearDeadFlags()
    {
        CurrentInputState = PlayerInputState.AllInput;
        deadFlagClears++;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public virtual void ResurrectFromBossKill()
    {
        resurrectionCalls++;
        nativeOther = GameManager.Instance.PrimaryPlayer == this
            ? GameManager.Instance.SecondaryPlayer : GameManager.Instance.PrimaryPlayer;
        StartCoroutine(NativeBossOuter());
    }

    private IEnumerator NativeBossOuter()
    {
        try
        {
            nativeOuterStarts++;
            SetInputOverride("revivepause");
            IsCurrentlyCoopReviving = true;
            yield return "fake-native-boss-start";
            healthHaver.health = 6f;
            healthHaver.Armor = ForceZeroHealthState ? 6f : 0f;
            healthHaver.IsVulnerable = true;
            CurrentInputState = PlayerInputState.AllInput;
            spriteAnimator.Play("boss_resurrect");
            nativeFullHeal++;
            yield return "fake-native-boss-full-tail";
        }
        finally
        {
            nativeDisposals++;
        }
    }
}

public sealed class RewardPedestal : MonoBehaviour
{
    public bool ReturnCoopPlayerOnLand;
    public RoomHandler parentRoom;
    public int landed;
    public int nativeGiveBack;

    public RewardPedestal()
    {
        gameObject = new GameObject();
        gameObject.Add(this);
    }

    public static RewardPedestal Spawn(RewardPedestal prefab, IntVector2 position, RoomHandler room)
    {
        RewardPedestal result = new RewardPedestal();
        result.parentRoom = room;
        return result;
    }

    private IEnumerator SpawnBehavior_CR()
    {
        yield return "fake-pedestal-air";
        landed++;
        if (ReturnCoopPlayerOnLand) nativeGiveBack++;
        yield return "fake-pedestal-landed";
    }
}

public sealed class GameManager : Component
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer { get; set; }
    public PlayerController SecondaryPlayer { get; set; }
    public GameType CurrentGameType { get; set; }
    public int NumberOfLivingPlayers { get; set; }
    public bool IsPaused { get; set; }
}

namespace Dungeonator
{
    public sealed class RoomHandler
    {
        public readonly string label;
        public bool excluded;
        public bool chestReward;
        public bool forge;
        public bool extraPedestals;
        public bool mastery;
        public int nativeForgeRestores;
        public readonly List<RewardPedestal> spawned = new List<RewardPedestal>();
        public RoomHandler(string value) { label = value; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void HandleBossClearReward()
        {
            if (excluded || chestReward) return;
            RewardPedestal prefab = new RewardPedestal();
            if (!forge)
            {
                RewardPedestal first = RewardPedestal.Spawn(prefab, new IntVector2(0, 0), this);
                spawned.Add(first);
                if (GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
                    && GameManager.Instance.NumberOfLivingPlayers == 1)
                    first.ReturnCoopPlayerOnLand = true;
                if (extraPedestals)
                    for (int index = 0; index < 8; index++)
                        spawned.Add(RewardPedestal.Spawn(prefab, new IntVector2(index, 0), this));
            }
            else if (forge && GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
                && GameManager.Instance.NumberOfLivingPlayers == 1)
            {
                nativeForgeRestores++;
                GameManager.Instance.SecondaryPlayer.ResurrectFromBossKill();
            }
            if (mastery)
                spawned.Add(RewardPedestal.Spawn(prefab, new IntVector2(2, 0), this));
        }
    }

    public static class RoomExtensions
    {
        private static readonly Dictionary<Vector2, RoomHandler> anchors = new Dictionary<Vector2, RoomHandler>();
        public static void Bind(Vector2 anchor, RoomHandler room) { anchors[anchor] = room; }
        public static void Reset() { anchors.Clear(); }
        public static RoomHandler GetAbsoluteRoom(this Vector2 anchor)
        {
            RoomHandler room;
            return anchors.TryGetValue(anchor, out room) ? room : null;
        }
        public static RoomHandler GetAbsoluteParentRoom(this RewardPedestal pedestal)
        {
            return pedestal != null ? pedestal.parentRoom : null;
        }
    }
}

public struct IntVector2
{
    public int x;
    public int y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}

public sealed class PlayerVitals
{
    public int deaths;
    public int sequence;
    public byte flags;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient { get; set; }
        private bool hosting;
        private bool sessionStarted;
        private byte mySlot;
        private int myFloor;
        private int hostFloorCounter;
        private bool settlementPending;
        private bool settlementFinalized;
        private byte terminalSettlementPhase;
        private byte[] finalSettlementPacket;
        private bool ClientEndingReplayRequired, victorySettlementRequested, nativeDeathPageOwnsSettlement;
        private bool settlementVisible;
        private bool panelOpen;
        private Guid participantId;
        private const int MaxPeers = 3;
        private const float PeerTimeout = 3f;
        private const uint Magic = 0x4D475445u;
        private const string CoopDownInput = "etgm-down";
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private bool localCloneWaiting, localGunSoulWaiting;
        private struct WaitBoundary { public byte Slot; }
        private WaitBoundary reconnectWait; // This revival fixture models a running world.
        private object gunSoulReset;
        private bool coopChestMode;
        private PlayerVitals localVitals = new PlayerVitals();
        private float vitalsSendTimer;
        private uint statsRevision;
        private float statsTimer;
        private IEnumerator cookieRevival;
        private PlayerController cookieRevivingPlayer;
        private PlayerController chestRevivingPlayer;
        private IEnumerator chestRevival;
        private int restoreNativeCalls;
        private bool lastRestoreHeal;
        private int ordinaryRestores;
        private int broadcastPackets;
        private int traversalStarts;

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
            public float lastRx;
            public bool recoveryRequired;
            public int floor;
        }

        private sealed class PlayerRunStats
        {
            public double damageTaken;
            public int revives;
            public int revision;
        }

        public EtgMultiplayerPlugin()
        {
            gameObject = new GameObject();
            gameObject.Add(this);
        }

        internal static void FxResetWorld()
        {
            UnityEngine.Object.ResetRegistry();
            Time.unscaledTime = 10f;
            RoomExtensions.Reset();
            Instance = null;
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer = new PlayerController();
            GameManager.Instance.SecondaryPlayer = new PlayerController();
            GameManager.Instance.CurrentGameType = GameManager.GameType.SINGLE_PLAYER;
            GameManager.Instance.NumberOfLivingPlayers = 1;
        }

        private static Guid FxSlotId(int slot)
        {
            byte[] bytes = new byte[16];
            bytes[0] = (byte)slot;
            bytes[1] = 0x60;
            return new Guid(bytes);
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
            GameManager.Instance.PrimaryPlayer = new PlayerController { ForceZeroHealthState = robot };
            Instance = plugin;
            return plugin;
        }

        internal static EtgMultiplayerPlugin FxHost(bool robot)
        {
            return FxEndpoint(false, 0, robot);
        }

        internal static EtgMultiplayerPlugin FxClient(int slot, bool robot)
        {
            return FxEndpoint(true, slot, robot);
        }

        internal void FxSetSession(bool value) { sessionStarted = value; }

        internal void FxSeedPeer(int slot, int floor)
        {
            Peer peer = new Peer();
            peer.assignedSlot = slot;
            peer.floor = floor;
            peer.lastRx = 1f;
            peers[new PeerHandle { id = slot }] = peer;
            remotePlayers[slot] = peer;
        }

        internal void FxSetPeerFloor(int slot, int floor)
        {
            Peer peer;
            if (remotePlayers.TryGetValue(slot, out peer)) peer.floor = floor;
        }

        internal void FxDisconnectPeer(int slot)
        {
            Peer peer;
            if (remotePlayers.TryGetValue(slot, out peer)) peer.lastRx = PeerTimeout + 1f;
        }

        internal void FxDown(int slot, RoomHandler room, int death)
        {
            Vector2 anchor = new Vector2(10f + slot, 3f);
            CoopLife life = GetCoopLife(slot);
            life.identity = FxSlotId(slot);
            life.deaths = death;
            life.revivedDeaths = death - 1;
            life.revival = CoopRevivalKind.Ordinary;
            life.anchor = anchor;
            SetLifePhase(life, LifePhaseDowned, LifeReasonLethal);
            RoomExtensions.Bind(anchor, room);
        }

        internal void FxMidRunWait(int slot, RoomHandler room, int death)
        {
            FxDown(slot, room, death);
            CoopLife life = GetCoopLife(slot);
            life.revivedDeaths = death;
            SetLifePhase(life, LifePhaseDowned, LifeReasonMidRunWait);
        }

        internal void FxStartLocalDown()
        {
            localDowned = true;
            localVitals.deaths = 1;
            localVitals.sequence = 0;
            localLifePhase = LifePhaseDowned;
            participantId = FxSlotId(mySlot);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.healthHaver.health = 0f;
            player.healthHaver.Armor = 0f;
            player.healthHaver.IsVulnerable = false;
            coopProtectedPlayer = player;
            coopProtectedPlayerId = player.GetInstanceID();
        }

        internal void FxSetOrdinaryReceipt(int slot, int death)
        {
            CoopLife life = GetCoopLife(slot);
            life.identity = participantId;
            life.deaths = death;
            life.revivedDeaths = death;
            life.reviveFloor = myFloor;
            life.revival = CoopRevivalKind.Ordinary;
            SetLifePhase(life, LifePhaseReviveCommitted, LifeReasonCommitted);
        }

        internal bool FxProcess(RoomHandler room, bool commit)
        {
            return ProcessBossRoomRevival(room, commit);
        }

        internal RewardPedestal FxPedestal(RoomHandler room)
        {
            RewardPedestal pedestal = new RewardPedestal();
            pedestal.parentRoom = room;
            return pedestal;
        }

        internal byte[] FxBuildLifePacket() { return BuildCoopLifePacket(); }
        internal void FxHandleLife(byte[] packet) { HandleCoopLife(packet); }
        internal void FxApplyLocal() { ApplyLocalCoopRevival(); }
        internal void FxClearBossRevival() { ClearBossRevival(); }
        internal int FxLifeRecordSize { get { return CoopLifeRecordSize; } }
        internal byte FxMsgCoopLife { get { return MsgCoopLife; } }
        internal int FxStartCount { get { return started.Count; } }
        internal int FxStopCount { get { return stopCalls; } }
        internal int FxRestoreNativeCalls { get { return restoreNativeCalls; } }
        internal bool FxLastRestoreHeal { get { return lastRestoreHeal; } }
        internal int FxOrdinaryRestores { get { return ordinaryRestores; } }
        internal int FxBroadcastPackets { get { return broadcastPackets; } }
        internal int FxTraversalStarts { get { return traversalStarts; } }
        internal bool FxHasBossRoutine { get { return bossRevival != null; } }
        internal PlayerController FxBossPlayer { get { return bossRevivingPlayer; } }
        internal byte FxLocalLifePhase { get { return localLifePhase; } }

        internal bool FxMoveBoss()
        {
            IEnumerator routine = bossRevival;
            return routine != null && routine.MoveNext();
        }

        internal bool FxLifeDowned(int slot) { return GetCoopLife(slot).downed; }
        internal CoopRevivalKind FxLifeRevival(int slot) { return GetCoopLife(slot).revival; }
        internal byte FxLifePhase(int slot) { return GetCoopLife(slot).phase; }
        internal uint FxLifeRevision(int slot) { return GetCoopLife(slot).lifeRevision; }

        private void ClearChestRevival()
        {
            if (chestRevival != null)
            {
                IEnumerator routine = chestRevival;
                StopCoroutine(routine);
                ((IDisposable)routine).Dispose();
                chestRevival = null;
                chestRevivingPlayer = null;
            }
        }
        private void ClearCookieRevival() { }

        private void ReleaseGhostCorpse(int slot) { }
        private bool RosterAllDead() { return false; }
        private void ApplyHostDirectedGhostWait() { }
        private IEnumerator RunHeroSacrifice(PlayerController player) { yield break; }
        private IEnumerator RunCookieRevival(PlayerController player) { yield break; }
        private IEnumerator RunChestRevival(PlayerController player, Vector2 anchor, bool delay) { yield break; }

        private void RestoreCoopPlayerNative(PlayerController player, bool heal, bool ownsSnapshot,
            bool savedPreventDamage, bool savedCollisions, Color savedColor, Action validate)
        {
            restoreNativeCalls++;
            lastRestoreHeal = heal;
            if (heal)
            {
                ordinaryRestores++;
                if (player.ForceZeroHealthState || player.healthHaver.maximum <= 0f)
                    player.healthHaver.Armor = Mathf.Max(2f, player.healthHaver.Armor);
                else
                    player.healthHaver.health = Mathf.Min(1f, player.healthHaver.maximum);
                player.healthHaver.IsVulnerable = true;
                player.CurrentInputState = PlayerInputState.AllInput;
            }
            player.ClearInputOverride(CoopDownInput);
        }

        private PlayerRunStats GetRunStats(int slot)
        {
            PlayerRunStats stats;
            if (!runStats.TryGetValue(slot, out stats))
            {
                stats = new PlayerRunStats();
                runStats[slot] = stats;
            }
            return stats;
        }

        private Guid ParticipantForSlot(int slot) { return FxSlotId(slot); }

        private bool LocalVitalsReady()
        {
            return sessionStarted && (IsClient ? mySlot > 0 : hosting);
        }

        private void UpdateCoopChestMode() { }
        private void SetCoopChestMode(bool enabled) { coopChestMode = enabled; }
        private void BroadcastRunPacket(byte[] packet) { broadcastPackets++; }
        private void LogBoth(string message) { }
        private void BeginRevivalTraversalTrace() { traversalStarts++; }
        private void RecoverCoopPitFall(PlayerController player) { }
        private void RestoreCoopStatusLayer(PlayerController player) { }
        private void ApplyHeroSacrificePause() { }
    }

    public static class BossRevivalTests
    {
        private static int checks;
        private static int failures;
        private static readonly Dictionary<int, OpCode> EmitOpcodesByValue = BuildEmitOpcodes();
        private static readonly DynamicMethod NativeLabelMethod =
            new DynamicMethod("BossRevivalNativeLabels", typeof(void), Type.EmptyTypes);
        private static readonly ILGenerator NativeLabelGenerator = NativeLabelMethod.GetILGenerator();

        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        private static void RunSelection()
        {
            EtgMultiplayerPlugin.FxResetWorld();
            EtgMultiplayerPlugin host = EtgMultiplayerPlugin.FxHost(false);
            RoomHandler roomA = new RoomHandler("A");
            RoomHandler roomB = new RoomHandler("B");
            host.FxSeedPeer(1, 2);
            host.FxSeedPeer(2, 2);
            host.FxSeedPeer(3, 2);
            host.FxDown(0, roomA, 1);
            host.FxDown(1, roomA, 1);
            host.FxDown(2, roomA, 1);
            host.FxDown(3, roomB, 1);
            Check(host.FxProcess(roomA, false), "actual boss selection finds same-room downed players");
            Check(host.FxLifeDowned(0) && host.FxLifeDowned(1) && host.FxLifeDowned(2),
                "actual boss marker does not commit before landing");
            Check(host.FxProcess(roomA, true), "actual boss landing commits multiple same-room players");
            Check(!host.FxLifeDowned(0) && !host.FxLifeDowned(1) && !host.FxLifeDowned(2),
                "actual boss landing commits every same-room downed player");
            Check(!host.FxLifeDowned(3) && host.FxLifeRevival(3) == CoopRevivalKind.Boss,
                "actual boss landing revives other-room same-floor downed player");
            uint revision = host.FxLifeRevision(1);
            Check(!host.FxProcess(roomA, true) && host.FxLifeRevision(1) == revision,
                "actual duplicate boss landing does not recommit");

            foreach (int deaths in new[] { 0, 2 })
            {
                EtgMultiplayerPlugin.FxResetWorld();
                host = EtgMultiplayerPlugin.FxHost(false);
                host.FxSeedPeer(1, 2);
                host.FxMidRunWait(1, roomA, deaths);
                RewardPedestal waiting = host.FxPedestal(roomA);
                EtgMultiplayerPlugin.BossRevivalPedestalCreated(waiting, roomA);
                Check(!waiting.ReturnCoopPlayerOnLand && !host.FxProcess(roomA, false),
                    "actual boss selection excludes midrun wait from reward marker");
                revision = host.FxLifeRevision(1);
                Check(!host.FxProcess(roomA, true) && host.FxLifeDowned(1)
                    && host.FxLifeRevision(1) == revision,
                    "actual boss commit excludes midrun wait regardless of death count");
            }

            EtgMultiplayerPlugin.FxResetWorld();
            host = EtgMultiplayerPlugin.FxHost(false);
            host.FxSeedPeer(1, 2);
            host.FxDown(1, roomA, 0);
            Check(!host.FxProcess(roomA, false) && !host.FxProcess(roomA, true) && host.FxLifeDowned(1),
                "actual boss selection excludes zero-death downed record");

            EtgMultiplayerPlugin.FxResetWorld();
            host = EtgMultiplayerPlugin.FxHost(false);
            host.FxSeedPeer(1, 3);
            roomA = new RoomHandler("floor");
            host.FxDown(1, roomA, 1);
            Check(!host.FxProcess(roomA, true) && host.FxLifeDowned(1),
                "actual boss floor filter keeps wrong-floor downed player");

            EtgMultiplayerPlugin.FxResetWorld();
            host = EtgMultiplayerPlugin.FxHost(false);
            host.FxSeedPeer(1, 2);
            roomA = new RoomHandler("offline-peer");
            host.FxDown(1, roomA, 1);
            host.FxDisconnectPeer(1);
            Check(!host.FxProcess(roomA, true) && host.FxLifeDowned(1),
                "actual boss disconnect filter keeps downed player");

            EtgMultiplayerPlugin.FxResetWorld();
            host = EtgMultiplayerPlugin.FxHost(false);
            host.FxSetSession(false);
            roomA = new RoomHandler("offline-session");
            host.FxDown(0, roomA, 1);
            Check(!host.FxProcess(roomA, true) && host.FxLifeDowned(0),
                "actual boss process requires live host session");

            EtgMultiplayerPlugin.FxResetWorld();
            EtgMultiplayerPlugin client = EtgMultiplayerPlugin.FxClient(1, false);
            roomA = new RoomHandler("client");
            client.FxDown(1, roomA, 1);
            Check(!client.FxProcess(roomA, true) && client.FxLifeDowned(1),
                "actual boss process is host only");
        }

        private static void RunHarmonyHooks(Harmony harmony)
        {
            MethodInfo reward = AccessTools.Method(typeof(RoomHandler), "HandleBossClearReward");
            MethodInfo landing = AccessTools.EnumeratorMoveNext(
                AccessTools.Method(typeof(RewardPedestal), "SpawnBehavior_CR"));
            MethodInfo resurrection = AccessTools.Method(typeof(PlayerController), "ResurrectFromBossKill");
            int installed = 0;
            foreach (MethodInfo method in new MethodInfo[] { reward, landing, resurrection })
            {
                Patches patches = Harmony.GetPatchInfo(method);
                if (patches != null)
                    foreach (Patch patch in patches.Transpilers)
                        if (patch.owner == harmony.Id) installed++;
            }
            Check(installed == 3, "actual WorldLoot installation attaches three Harmony transpilers");
            Console.WriteLine("HARMONY_TARGETS patched=" + installed
                + " expected=3 targets=fake gameAssemblyLoaded=false");

            EtgMultiplayerPlugin.FxResetWorld();
            EtgMultiplayerPlugin host = EtgMultiplayerPlugin.FxHost(false);
            RoomHandler room = new RoomHandler("hook-normal") { extraPedestals = true, mastery = true };
            RoomHandler otherRoom = new RoomHandler("hook-other");
            host.FxSeedPeer(1, 2);
            host.FxSeedPeer(2, 2);
            host.FxSeedPeer(3, 2);
            host.FxDown(1, room, 1);
            host.FxDown(2, room, 1);
            host.FxDown(3, otherRoom, 1);
            room.HandleBossClearReward();
            Check(room.spawned.Count == 10, "Harmony reward keeps first extra and mastery pedestal counts");
            RewardPedestal first = room.spawned[0];
            Check(first.ReturnCoopPlayerOnLand, "Harmony first reward pedestal is armed by product installer");
            bool onlyFirst = true;
            for (int index = 1; index < room.spawned.Count; index++)
                onlyFirst &= !room.spawned[index].ReturnCoopPlayerOnLand;
            Check(onlyFirst, "Harmony extra and mastery pedestals remain unarmed");
            Check(host.FxLifeDowned(1) && host.FxLifeDowned(2), "Harmony spawn marker never revives before landing");
            IEnumerator falling = (IEnumerator)AccessTools.Method(typeof(RewardPedestal), "SpawnBehavior_CR")
                .Invoke(first, null);
            Check(falling.MoveNext() && first.landed == 0 && host.FxLifeDowned(1),
                "Harmony iterator retains pre-landing yield");
            Check(falling.MoveNext() && first.landed == 1 && !host.FxLifeDowned(1) && !host.FxLifeDowned(2),
                "Harmony iterator landing revives all downed room occupants");
            Check(!host.FxLifeDowned(3) && first.nativeGiveBack == 0 && !first.ReturnCoopPlayerOnLand,
                "Harmony landing includes other room and bypasses native secondary body");
            uint revision = host.FxLifeRevision(1);
            Check(!falling.MoveNext() && host.FxLifeRevision(1) == revision,
                "Harmony landing iterator tail does not recommit");

            foreach (bool chest in new bool[] { false, true })
            {
                EtgMultiplayerPlugin.FxResetWorld();
                host = EtgMultiplayerPlugin.FxHost(false);
                room = new RoomHandler("hook-early-return") { excluded = !chest, chestReward = chest };
                host.FxSeedPeer(1, 2);
                host.FxDown(1, room, 1);
                room.HandleBossClearReward();
                Check(room.spawned.Count == 0 && host.FxLifeDowned(1),
                    "Harmony original early return never grants boss revival chest=" + chest);
            }

            EtgMultiplayerPlugin.FxResetWorld();
            host = EtgMultiplayerPlugin.FxHost(false);
            room = new RoomHandler("hook-forge") { forge = true, mastery = true };
            host.FxSeedPeer(1, 2);
            host.FxDown(1, otherRoom, 1);
            host.FxSeedPeer(2, 2);
            host.FxMidRunWait(2, room, 0);
            room.HandleBossClearReward();
            Check(!host.FxLifeDowned(1) && host.FxLifeRevival(1) == CoopRevivalKind.Boss,
                "Harmony Forge original branch commits cross-room typed revival without a landing");
            Check(host.FxLifeDowned(2), "Harmony Forge preserves midrun wait");
            Check(room.nativeForgeRestores == 0 && room.spawned.Count == 1
                && !room.spawned[0].ReturnCoopPlayerOnLand,
                "Harmony Forge preserves mastery and skips native secondary revival");

            EtgMultiplayerPlugin.FxResetWorld();
            EtgMultiplayerPlugin client = EtgMultiplayerPlugin.FxClient(1, false);
            room = new RoomHandler("hook-client");
            client.FxDown(1, room, 1);
            room.HandleBossClearReward();
            Check(!room.spawned[0].ReturnCoopPlayerOnLand && client.FxLifeDowned(1),
                "Harmony client reward cannot authorize a revival");

            EtgMultiplayerPlugin.FxResetWorld();
            GameManager.Instance.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
            room = new RoomHandler("hook-native");
            room.HandleBossClearReward();
            first = room.spawned[0];
            Check(first.ReturnCoopPlayerOnLand, "Harmony offline reward keeps native cooperative flag");
            falling = (IEnumerator)AccessTools.Method(typeof(RewardPedestal), "SpawnBehavior_CR")
                .Invoke(first, null);
            falling.MoveNext();
            falling.MoveNext();
            Check(first.nativeGiveBack == 1, "Harmony offline landing keeps native secondary branch");
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.ResurrectFromBossKill();
            Check(ReferenceEquals(player.nativeOther, GameManager.Instance.SecondaryPlayer)
                && player.started.Count == 1 && player.nativeOuterStarts == 1,
                "Harmony offline resurrection retains native other player and scheduler");
        }

        private static void RunPedestalLanding()
        {
            EtgMultiplayerPlugin.FxResetWorld();
            EtgMultiplayerPlugin host = EtgMultiplayerPlugin.FxHost(false);
            host.FxSeedPeer(1, 2);
            RoomHandler room = new RoomHandler("boss");
            host.FxDown(1, room, 1);
            RewardPedestal first = host.FxPedestal(room);
            RewardPedestal result = EtgMultiplayerPlugin.BossRevivalPedestalCreated(first, room);
            Check(ReferenceEquals(result, first) && first.ReturnCoopPlayerOnLand,
                "actual boss pedestal marker arms the original return flag");
            Check(host.FxLifeDowned(1) && host.FxLifeRevival(1) == CoopRevivalKind.Ordinary,
                "actual boss pedestal marker does not commit early");
            Check(!EtgMultiplayerPlugin.BossPedestalReturnFlag(first)
                && !first.ReturnCoopPlayerOnLand
                && !host.FxLifeDowned(1)
                && host.FxLifeRevival(1) == CoopRevivalKind.Boss,
                "actual boss landing commits typed Boss and clears the marker");
            uint revision = host.FxLifeRevision(1);
            Check(!EtgMultiplayerPlugin.BossPedestalReturnFlag(first)
                && host.FxLifeRevision(1) == revision,
                "actual duplicate boss landing does not recommit");
            RewardPedestal after = host.FxPedestal(room);
            EtgMultiplayerPlugin.BossRevivalPedestalCreated(after, room);
            Check(!after.ReturnCoopPlayerOnLand,
                "actual boss pedestal after landing is not armed");

            EtgMultiplayerPlugin.FxResetWorld();
            host = EtgMultiplayerPlugin.FxHost(false);
            host.FxSetSession(false);
            room = new RoomHandler("offline-marker");
            RewardPedestal offline = host.FxPedestal(room);
            offline.ReturnCoopPlayerOnLand = true;
            EtgMultiplayerPlugin.BossRevivalPedestalCreated(offline, room);
            Check(offline.ReturnCoopPlayerOnLand
                && EtgMultiplayerPlugin.BossPedestalReturnFlag(offline),
                "actual offline boss pedestal preserves the native flag");

            EtgMultiplayerPlugin.FxResetWorld();
            EtgMultiplayerPlugin client = EtgMultiplayerPlugin.FxClient(1, false);
            room = new RoomHandler("client-marker");
            client.FxDown(1, room, 1);
            RewardPedestal clientPedestal = client.FxPedestal(room);
            EtgMultiplayerPlugin.BossRevivalPedestalCreated(clientPedestal, room);
            Check(!clientPedestal.ReturnCoopPlayerOnLand
                && !EtgMultiplayerPlugin.BossPedestalReturnFlag(clientPedestal)
                && client.FxLifeDowned(1),
                "actual client boss pedestal never commits");
        }

        private static byte[] BuildBossPacket()
        {
            EtgMultiplayerPlugin.FxResetWorld();
            EtgMultiplayerPlugin host = EtgMultiplayerPlugin.FxHost(false);
            host.FxSeedPeer(1, 2);
            RoomHandler room = new RoomHandler("wire");
            host.FxDown(1, room, 1);
            host.FxProcess(room, true);
            return host.FxBuildLifePacket();
        }

        private static EtgMultiplayerPlugin StartBossOwner(byte[] packet, bool robot, out PlayerController player)
        {
            EtgMultiplayerPlugin.FxResetWorld();
            EtgMultiplayerPlugin client = EtgMultiplayerPlugin.FxClient(1, robot);
            client.FxStartLocalDown();
            client.FxHandleLife(packet);
            player = GameManager.Instance.PrimaryPlayer;
            return client;
        }

        private static void RunWireAndOwner()
        {
            byte[] packet = BuildBossPacket();
            Check(EtgMultiplayerPlugin.Instance.FxMsgCoopLife == 0x60,
                "actual 0x60 typed life message is reused");
            Check(WireProtocol.Revision == 255, "actual protocol revision is 255");
            Check((byte)CoopRevivalKind.Boss == 5, "actual Boss revival kind is five");
            Check(packet.Length == 16 + 4 * EtgMultiplayerPlugin.Instance.FxLifeRecordSize,
                "actual 0x60 keeps its existing packet length");
            Check(packet[4] == EtgMultiplayerPlugin.Instance.FxMsgCoopLife
                && packet[16 + EtgMultiplayerPlugin.Instance.FxLifeRecordSize + 51]
                    == (byte)CoopRevivalKind.Boss,
                "FAIL actual 0x60 byte51 encodes Boss five");

            foreach (bool robot in new bool[] { false, true })
            {
                PlayerController player;
                EtgMultiplayerPlugin client = StartBossOwner(packet, robot, out player);
                Check(client.FxHasBossRoutine
                    && ReferenceEquals(client.FxBossPlayer, player)
                    && client.FxStartCount == 1,
                    "actual owner starts one boss native shell");
                Check(ReferenceEquals(player.nativeOther, player) && player.started.Count == 0,
                    "Harmony owner shell captures the coroutine and substitutes only its own secondary");
                Check(player.HasInputOverride("revivepause")
                    && player.IsCurrentlyCoopReviving,
                    "actual fake native first stage owns revivepause and reviving flag");
                int starts = client.FxStartCount;
                client.FxApplyLocal();
                Check(client.FxStartCount == starts,
                    "actual duplicate boss owner receipt does not restart");
                Check(player.healthHaver.health == 0f && client.FxRestoreNativeCalls == 0,
                    "actual boss restore waits for the native tail");
                Check(client.FxMoveBoss()
                    && player.resurrectionCalls == 1
                    && player.nativeOuterStarts == 1,
                    "actual boss native outer advances after the first yield");
                Check(player.nativeFullHeal == 1
                    && player.healthHaver.health == 6f
                    && player.healthHaver.Armor == (robot ? 6f : 0f)
                    && player.spriteAnimator.played == "boss_resurrect"
                    && player.CurrentInputState == PlayerInputState.AllInput,
                    "actual boss native full tail preserves six health robot armor clip and input");
                Check(client.FxRestoreNativeCalls == 0,
                    "actual boss owner does not restore before the native tail completes");
                Check(!client.FxMoveBoss()
                    && client.FxRestoreNativeCalls == 1
                    && !client.FxLastRestoreHeal
                    && client.FxOrdinaryRestores == 0,
                    "actual boss owner uses the original RestoreCoopPlayer false path");
                Check(player.healthHaver.health == 6f
                    && player.healthHaver.Armor == (robot ? 6f : 0f),
                    "FAIL actual boss tail keeps six health and robot armor");
                Check(!client.FxHasBossRoutine
                    && client.FxBossPlayer == null
                    && player.nativeDisposals == 1
                    && player.deadFlagClears == 1
                    && player.healthHaver.IsVulnerable
                    && !player.HasInputOverride("revivepause")
                    && !player.IsCurrentlyCoopReviving
                    && client.FxLocalLifePhase == 5,
                    "actual boss tail clears native shell and restores original final state");
            }
        }

        private static void RunOrdinaryRescue()
        {
            EtgMultiplayerPlugin.FxResetWorld();
            EtgMultiplayerPlugin client = EtgMultiplayerPlugin.FxClient(1, true);
            client.FxStartLocalDown();
            client.FxSetOrdinaryReceipt(1, 1);
            client.FxApplyLocal();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Check(client.FxRestoreNativeCalls == 1
                && client.FxLastRestoreHeal
                && client.FxOrdinaryRestores == 1
                && !client.FxHasBossRoutine,
                "actual ordinary rescue keeps the original true restore path");
            Check(player.healthHaver.Armor == 2f
                && !player.HasInputOverride("revivepause")
                && !player.IsCurrentlyCoopReviving,
                "actual ordinary rescue does not take the boss cancellation tail");
        }

        private static void RunCancellation()
        {
            byte[] packet = BuildBossPacket();
            PlayerController player;
            EtgMultiplayerPlugin client = StartBossOwner(packet, false, out player);
            Check(client.FxHasBossRoutine
                && player.HasInputOverride("revivepause")
                && player.IsCurrentlyCoopReviving,
                "actual boss cancellation starts from the native first stage");
            client.FxClearBossRevival();
            Check(client.FxStopCount == 1
                && !client.FxHasBossRoutine
                && client.FxBossPlayer == null
                && player.nativeDisposals == 1,
                "actual boss clear stops and disposes the owned native shell");
            Check(!player.HasInputOverride("revivepause")
                && !player.IsCurrentlyCoopReviving
                && player.deadFlagClears == 1
                && player.healthHaver.IsVulnerable,
                "actual boss clear restores the original final state");
            Check(client.FxRestoreNativeCalls == 0,
                "actual boss clear does not claim a completed native restore");
        }

        private static void RunStaticSources(string sourceDirectory)
        {
            string floors = File.ReadAllText(Path.Combine(sourceDirectory, "EtgMultiplayerFloors.cs"));
            string reconnect = File.ReadAllText(Path.Combine(sourceDirectory, "EtgMultiplayerReconnect.cs"));
            string environment = File.ReadAllText(Path.Combine(sourceDirectory, "EtgMultiplayerEnvironment.cs"));
            string cookie = File.ReadAllText(Path.Combine(sourceDirectory, "EtgMultiplayerFriendshipCookie.cs"));
            Check(MethodBody(floors, "private void BeginClientFloorWait(FloorDescriptor floor)")
                .Contains("ClearBossRevival();"),
                "static BeginClientFloorWait clears the owned boss revival");
            string prepare = MethodBody(reconnect, "private void PrepareClientRecovery(PeerHandle target)");
            string reset = MethodBody(reconnect, "private void ResetCurrentClientForReconnect()");
            Check(prepare.Contains("ClearBossRevival();")
                && reset.Contains("ClearBossRevival();"),
                "static client recovery paths clear the owned boss revival");
            string clear = MethodBody(environment, "private void ClearEnvironmentState()");
            Check(clear.Contains("if (bossRevival != null) RestoreCoopPlayer(bossRevivingPlayer.healthHaver.IsDead);")
                && clear.IndexOf("StopCoroutine(bossRevival", StringComparison.Ordinal) < 0,
                "static active boss environment clear uses the original restore tail");
            string cookieOther = MethodBody(cookie,
                "public static PlayerController CookieRevivalOtherPlayer(GameManager game, PlayerController player)");
            string cookieUI = MethodBody(cookie,
                "public static void CookieRevivalPlayerUI(GameUIRoot ui, PlayerController player)");
            Check(cookieOther.Contains("bossRevivingPlayer")
                && cookieUI.Contains("bossRevivingPlayer"),
                "static cookie other and UI paths include the boss owner");
        }

        private static string MethodBody(string source, string signature)
        {
            int start = source.IndexOf(signature, StringComparison.Ordinal);
            if (start < 0) return string.Empty;
            int open = source.IndexOf('{', start);
            if (open < 0) return string.Empty;
            int depth = 0;
            for (int i = open; i < source.Length; i++)
            {
                if (source[i] == '{') depth++;
                else if (source[i] == '}')
                {
                    depth--;
                    if (depth == 0) return source.Substring(open, i - open + 1);
                }
            }
            return string.Empty;
        }

        private static void RunNativeMetadata(string assemblyPath)
        {
            int bossHooks = 0;
            int pedestalHooks = 0;
            int resurrectionHooks = 0;
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath))
            {
                List<TypeDefinition> types = AllTypes(assembly.MainModule.Types);
                MethodDefinition bossClear = FindMethod(FindType(types, "Dungeonator.RoomHandler"),
                    "HandleBossClearReward");
                List<CodeInstruction> bossInput = NativeInstructions(bossClear);
                MethodInfo spawn = AccessTools.Method(typeof(RewardPedestal), "Spawn",
                    new Type[] { typeof(RewardPedestal), typeof(IntVector2), typeof(RoomHandler) });
                MethodInfo gameType = AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType");
                MethodInfo created = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                    "BossRevivalPedestalCreated");
                MethodInfo forge = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                    "BossRevivalForgeGameType");
                int spawnSites = 0;
                int gameTypes = 0;
                for (int i = 0; i < bossInput.Count; i++)
                {
                    if (bossInput[i].Calls(spawn)) spawnSites++;
                    if (bossInput[i].Calls(gameType)) gameTypes++;
                }
                Check(spawnSites == 3,
                    "actual HandleBossClearReward has three three-arg pedestal spawn sites");
                Check(gameTypes == 2,
                    "actual HandleBossClearReward has exactly two game type reads");
                List<CodeInstruction> bossOutput = new List<CodeInstruction>(
                    EtgMultiplayerPlugin.BossRoomRewardTranspiler(bossInput));
                int spawnSeen = 0;
                int gameTypeSeen = 0;
                int createdHooks = 0;
                int forgeHooks = 0;
                bool firstSpawnHook = false;
                bool secondGameTypeHook = false;
                for (int i = 0; i < bossOutput.Count; i++)
                {
                    if (bossOutput[i].Calls(spawn)) spawnSeen++;
                    if (bossOutput[i].Calls(gameType)) gameTypeSeen++;
                    if (bossOutput[i].Calls(created))
                    {
                        createdHooks++;
                        if (i >= 2 && bossOutput[i - 1].opcode == EmitOpCodes.Ldarg_0
                            && bossOutput[i - 2].Calls(spawn) && spawnSeen == 1)
                            firstSpawnHook = true;
                    }
                    if (bossOutput[i].Calls(forge))
                    {
                        forgeHooks++;
                        if (i >= 2 && bossOutput[i - 1].opcode == EmitOpCodes.Ldarg_0
                            && bossOutput[i - 2].Calls(gameType) && gameTypeSeen == 2)
                            secondGameTypeHook = true;
                    }
                }
                Check(createdHooks == 1
                    && forgeHooks == 1
                    && firstSpawnHook
                    && secondGameTypeHook
                    && bossOutput.Count == bossInput.Count + 4,
                    "actual boss reward transpiler hooks only first spawn and second game type");
                bossHooks = 2;

                MethodDefinition spawnMoveNext = FindSpawnMoveNext(types);
                List<CodeInstruction> pedestalInput = NativeInstructions(spawnMoveNext);
                FieldInfo returnFlag = AccessTools.Field(typeof(RewardPedestal),
                    "ReturnCoopPlayerOnLand");
                int nativeReturnFlags = 0;
                for (int i = 0; i < pedestalInput.Count; i++)
                    if (pedestalInput[i].opcode == EmitOpCodes.Ldfld
                        && Equals(pedestalInput[i].operand, returnFlag)) nativeReturnFlags++;
                List<CodeInstruction> pedestalOutput = new List<CodeInstruction>(
                    EtgMultiplayerPlugin.BossPedestalRevivalTranspiler(pedestalInput));
                MethodInfo returnHook = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                    "BossPedestalReturnFlag");
                int returnHooks = 0;
                int remainingReturnFlags = 0;
                for (int i = 0; i < pedestalOutput.Count; i++)
                {
                    if (pedestalOutput[i].Calls(returnHook)) returnHooks++;
                    if (pedestalOutput[i].opcode == EmitOpCodes.Ldfld
                        && Equals(pedestalOutput[i].operand, returnFlag)) remainingReturnFlags++;
                }
                Check(nativeReturnFlags == 1
                    && returnHooks == 1
                    && remainingReturnFlags == 0
                    && NativeLabelsMatch(pedestalInput, pedestalOutput),
                    "actual SpawnBehavior MoveNext rewrites one return flag");
                pedestalHooks = 1;

                MethodDefinition resurrect = FindMethod(FindType(types, "PlayerController"),
                    "ResurrectFromBossKill");
                Check(resurrect.IsVirtual, "actual ResurrectFromBossKill is the virtual player method");
                List<CodeInstruction> resurrectInput = NativeInstructions(resurrect);
                MethodInfo secondary = AccessTools.PropertyGetter(typeof(GameManager),
                    "SecondaryPlayer");
                MethodInfo start = AccessTools.Method(typeof(MonoBehaviour), "StartCoroutine",
                    new Type[] { typeof(IEnumerator) });
                int nativeSecondary = 0;
                int nativeStarts = 0;
                for (int i = 0; i < resurrectInput.Count; i++)
                {
                    if (resurrectInput[i].Calls(secondary)) nativeSecondary++;
                    if (resurrectInput[i].Calls(start)) nativeStarts++;
                }
                List<CodeInstruction> resurrectOutput = new List<CodeInstruction>(
                    EtgMultiplayerPlugin.BossResurrectionTranspiler(resurrectInput));
                MethodInfo otherHook = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                    "BossRevivalOtherPlayer");
                MethodInfo startHook = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                    "StartBossNativeRevival");
                int otherHooks = 0;
                int startHooks = 0;
                int remainingSecondary = 0;
                int remainingStarts = 0;
                for (int i = 0; i < resurrectOutput.Count; i++)
                {
                    if (resurrectOutput[i].Calls(otherHook)) otherHooks++;
                    if (resurrectOutput[i].Calls(startHook)) startHooks++;
                    if (resurrectOutput[i].Calls(secondary)) remainingSecondary++;
                    if (resurrectOutput[i].Calls(start)) remainingStarts++;
                }
                Check(nativeSecondary == 1
                    && nativeStarts == 1
                    && otherHooks == 1
                    && startHooks == 1
                    && remainingSecondary == 0
                    && remainingStarts == 0
                    && NativeLabelsMatch(resurrectInput, resurrectOutput),
                    "actual ResurrectFromBossKill rewrites one other player and one start call");
                resurrectionHooks = 2;
            }
            int total = bossHooks + pedestalHooks + resurrectionHooks;
            Check(total == 5, "actual boss native interface count is five");
            Console.WriteLine("NATIVE_BINDINGS bossRoom=" + bossHooks
                + " pedestal=" + pedestalHooks
                + " resurrection=" + resurrectionHooks
                + " total=" + total);
        }

        private static List<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> roots)
        {
            List<TypeDefinition> result = new List<TypeDefinition>();
            foreach (TypeDefinition type in roots)
            {
                result.Add(type);
                result.AddRange(AllTypes(type.NestedTypes));
            }
            return result;
        }

        private static TypeDefinition FindType(List<TypeDefinition> types, string fullName)
        {
            for (int i = 0; i < types.Count; i++)
                if (types[i].FullName == fullName) return types[i];
            throw new InvalidOperationException("native type " + fullName);
        }

        private static MethodDefinition FindMethod(TypeDefinition type, string name)
        {
            foreach (MethodDefinition method in type.Methods)
                if (method.Name == name && method.HasBody) return method;
            throw new InvalidOperationException("native method " + name);
        }

        private static MethodDefinition FindSpawnMoveNext(List<TypeDefinition> types)
        {
            for (int i = 0; i < types.Count; i++)
            {
                TypeDefinition type = types[i];
                if (type.FullName.IndexOf("RewardPedestal/<SpawnBehavior_CR>",
                        StringComparison.Ordinal) < 0) continue;
                foreach (MethodDefinition method in type.Methods)
                    if (method.Name == "MoveNext" && method.HasBody) return method;
            }
            throw new InvalidOperationException("native reward pedestal move next");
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
                Mono.Cecil.MethodReference call = operand as Mono.Cecil.MethodReference;
                if (call != null)
                {
                    MethodInfo mapped = NativeMethod(call);
                    if (mapped != null) operand = mapped;
                }
                Mono.Cecil.FieldReference field = operand as Mono.Cecil.FieldReference;
                if (field != null)
                {
                    FieldInfo mapped = NativeField(field);
                    if (mapped != null) operand = mapped;
                }
                Mono.Cecil.Cil.Instruction target = operand as Mono.Cecil.Cil.Instruction;
                Label targetLabel;
                if (target != null && labels.TryGetValue(target, out targetLabel)) operand = targetLabel;
                Mono.Cecil.Cil.Instruction[] targets = operand as Mono.Cecil.Cil.Instruction[];
                if (targets != null)
                {
                    Label[] mapped = new Label[targets.Length];
                    for (int i = 0; i < targets.Length; i++)
                    {
                        Label branch;
                        mapped[i] = labels.TryGetValue(targets[i], out branch)
                            ? branch : NextNativeLabel();
                    }
                    operand = mapped;
                }
                CodeInstruction output = new CodeInstruction(NativeOpcode(instruction.OpCode), operand);
                output.labels.Add(labels[instruction]);
                result.Add(output);
            }
            return result;
        }

        private static MethodInfo NativeMethod(Mono.Cecil.MethodReference call)
        {
            if (call.DeclaringType.Name == "RewardPedestal"
                && call.Name == "Spawn" && call.Parameters.Count == 3)
                return AccessTools.Method(typeof(RewardPedestal), "Spawn",
                    new Type[] { typeof(RewardPedestal), typeof(IntVector2), typeof(RoomHandler) });
            if (call.DeclaringType.Name == "GameManager" && call.Name == "get_CurrentGameType")
                return AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType");
            if (call.DeclaringType.Name == "GameManager" && call.Name == "get_SecondaryPlayer")
                return AccessTools.PropertyGetter(typeof(GameManager), "SecondaryPlayer");
            if (call.Name == "StartCoroutine" && call.Parameters.Count == 1)
                return AccessTools.Method(typeof(MonoBehaviour), "StartCoroutine",
                    new Type[] { typeof(IEnumerator) });
            return null;
        }

        private static FieldInfo NativeField(Mono.Cecil.FieldReference field)
        {
            if (field.DeclaringType.Name == "RewardPedestal"
                && field.Name == "ReturnCoopPlayerOnLand")
                return AccessTools.Field(typeof(RewardPedestal), "ReturnCoopPlayerOnLand");
            return null;
        }

        private static Label NextNativeLabel()
        {
            return NativeLabelGenerator.DefineLabel();
        }

        private static bool NativeLabelsMatch(List<CodeInstruction> input, List<CodeInstruction> output)
        {
            if (input.Count != output.Count) return false;
            for (int i = 0; i < input.Count; i++)
            {
                if (input[i].labels.Count != output[i].labels.Count) return false;
                for (int j = 0; j < input[i].labels.Count; j++)
                    if (!input[i].labels[j].Equals(output[i].labels[j])) return false;
            }
            return true;
        }

        private static Dictionary<int, OpCode> BuildEmitOpcodes()
        {
            Dictionary<int, OpCode> result = new Dictionary<int, OpCode>();
            foreach (FieldInfo field in typeof(EmitOpCodes).GetFields(
                BindingFlags.Public | BindingFlags.Static))
            {
                OpCode opcode = (OpCode)field.GetValue(null);
                if (!result.ContainsKey(opcode.Value)) result[opcode.Value] = opcode;
            }
            return result;
        }

        private static OpCode NativeOpcode(Mono.Cecil.Cil.OpCode opcode)
        {
            OpCode result;
            if (!EmitOpcodesByValue.TryGetValue(opcode.Value, out result))
                throw new InvalidOperationException("native opcode " + opcode.Name);
            return result;
        }

        private static void RunTests(string assemblyPath, string sourceDirectory)
        {
            Harmony harmony = new Harmony("etgm.tests.boss-revival-hooks");
            EtgMultiplayerPlugin.FxInstallBossHooks(harmony);
            RunHarmonyHooks(harmony);
            EtgMultiplayerPlugin.FxResetWorld();
            RunSelection();
            EtgMultiplayerPlugin.FxResetWorld();
            RunPedestalLanding();
            EtgMultiplayerPlugin.FxResetWorld();
            RunWireAndOwner();
            EtgMultiplayerPlugin.FxResetWorld();
            RunOrdinaryRescue();
            EtgMultiplayerPlugin.FxResetWorld();
            RunCancellation();
            RunStaticSources(sourceDirectory);
            RunNativeMetadata(assemblyPath);
        }

        public static int Main(string[] arguments)
        {
            try
            {
                if (arguments == null || arguments.Length < 2)
                    throw new ArgumentException("assembly path and source directory");
                RunTests(arguments[0], arguments[1]);
            }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine("FAIL harness " + error.GetType().Name + " " + error.Message);
            }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false gameAssemblyLoaded=false"
                + " cancellationSourceOnly=true");
            return failures == 0 ? 0 : 1;
        }
    }
}
