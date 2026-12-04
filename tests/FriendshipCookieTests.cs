using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static);
        }
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static);
        }
    }

    public sealed class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public readonly List<string> labels = new List<string>();
        public CodeInstruction(OpCode opcode, object operand)
        {
            this.opcode = opcode;
            this.operand = operand;
        }
        public CodeInstruction(CodeInstruction source)
        {
            opcode = source.opcode;
            operand = source.operand;
            labels.AddRange(source.labels);
        }
        public bool Calls(MethodInfo method)
        {
            return Equals(operand, method) && (opcode == OpCodes.Call || opcode == OpCodes.Callvirt);
        }
    }
}

namespace UnityEngine
{
    public struct Color { public static Color white { get { return new Color(); } } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public RoomHandler GetAbsoluteRoom() { return RoomHandler.Shared; }
        public static Vector2 operator +(Vector2 left, Vector2 right)
        { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right)
        { return new Vector2(left.x - right.x, left.y - right.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public static class Time { public static float unscaledTime = 10f; }
    public static class Mathf
    {
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
}

namespace Dungeonator
{
    public sealed class RoomHandler { public static readonly RoomHandler Shared = new RoomHandler(); }
}
public enum ColliderType { HitBox }
public enum PlayerInputState { AllInput, NoInput }
public sealed class tk2dSpriteAnimationClip { public string name; }
public sealed class MockAnimator
{
    public bool hasChestClip = true;
    public string played;
    public tk2dSpriteAnimationClip GetClipByName(string name)
    {
        return !hasChestClip && name.StartsWith("chest_recover") ? null
            : new tk2dSpriteAnimationClip { name = name };
    }
}
public sealed class MockBody
{
    public Vector2 center;
    public Vector2 GetUnitCenter(ColliderType type) { return center; }
    public void Reinitialize() { }
}
public sealed class MockTransform { public Vector3 position; }
public sealed class HealthHaver
{
    public float maximum = 6f, health, Armor;
    public bool IsVulnerable = true, PreventAllDamage;
    public bool IsDead { get { return health <= 0f && Armor <= 0f; } }
}
public sealed class PlayerController
{
    private static int nextId;
    private readonly int id = ++nextId;
    public readonly MockTransform transform = new MockTransform();
    public readonly MockBody specRigidbody = new MockBody();
    public readonly MockAnimator spriteAnimator = new MockAnimator();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly HashSet<string> input = new HashSet<string>();
    public readonly List<string> effects = new List<string>();
    public bool ForceZeroHealthState, UseArmorlessAnim, IsCurrentlyCoopReviving, throwAtTail, IsGhost;
    public int nativeDisposals, deadFlagClears;
    private RoomHandler m_currentRoom, m_roomBeforeExit, m_previousExitLinkedRoom;
    private bool m_inExitLastFrame;
    public bool InExitCell;
    public object CurrentExitCell;
    public PlayerInputState CurrentInputState;
    public Vector2 CenterPosition { get { return specRigidbody.center; } }
    public int GetInstanceID() { return id; }
    public void ClearInputOverride(string reason) { input.Remove(reason); }
    public void ClearDeadFlags() { CurrentInputState = PlayerInputState.AllInput; deadFlagClears++; }
    private IEnumerator CoopResurrectInternal(Vector3 position, tk2dSpriteAnimationClip clip, bool chest)
    {
        effects.Add("Blank5");
        effects.Add("GhostVFX");
        IsCurrentlyCoopReviving = true;
        input.Add("revivepause");
        try
        {
            yield return "pause";
            ClearInputOverride("revivepause");
            IsCurrentlyCoopReviving = false;
            EtgMultiplayer.EtgMultiplayerPlugin.CookieRevivalPlayerUI(GameUIRoot.Instance, this);
            healthHaver.health = healthHaver.maximum;
            if (ForceZeroHealthState) healthHaver.Armor = 6f;
            effects.Add("FullHeal");
            if (ForceZeroHealthState) effects.Add("Robot6");
            spriteAnimator.played = clip.name;
            yield return "clip";
            if (throwAtTail) throw new InvalidOperationException("FAKE_NATIVE_ERROR");
            effects.Add("InputAll");
            CurrentInputState = PlayerInputState.AllInput;
            healthHaver.IsVulnerable = true;
        }
        finally { nativeDisposals++; }
    }
}
public class PlayerItem
{
    public int PickupObjectId;
    public PlayerItem(int itemId) { PickupObjectId = itemId; }
}
public sealed class HealPlayerItem : PlayerItem
{
    public HealPlayerItem(int itemId = 412) : base(itemId) { }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public bool IsPaused, nativeCoop;
    public PlayerController GetOtherPlayer(PlayerController player)
    { return nativeCoop ? (player == PrimaryPlayer ? SecondaryPlayer : PrimaryPlayer) : null; }
}
public sealed class Chest
{
    public static int toggles;
    public static void ToggleCoopChests(bool down) { toggles++; }
}
public sealed class dfPanel { public bool IsVisible; }
public sealed class MockHudController
{
    public readonly dfPanel panel = new dfPanel();
    public bool visible, temporarilyPreventVisible = true;
    public dfPanel GetComponent<T>() { return panel; }
    public void ToggleRenderers(bool value) { visible = value; }
}
public sealed class GameUIRoot
{
    public static GameUIRoot Instance;
    public readonly MockHudController[] ammoControllers = { new MockHudController(), new MockHudController() };
    public readonly MockHudController[] itemControllers = { new MockHudController(), new MockHudController() };
    public int nativeCalls;
    public void ReenableCoopPlayerUI(PlayerController player) { nativeCalls++; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private const float PeerTimeout = 10f;
        private const uint Magic = 0x4D475445;
        private const byte ActiveProfileHeal = 6;
        private sealed class Peer
        {
            public int assignedSlot, floor = 2;
            public float lastRx, lastPacketTime = Time.unscaledTime;
            public bool recoveryRequired, hasPos = true;
            public Vector2 netPos;
        }
        private sealed class PlayerVitals { public int deaths; public uint sequence; public byte flags; public Vector2 hitboxOffset; }
        private sealed class PlayerRunStats { public int revives; public uint revision; }
        private sealed class RescueChannel { }
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting = true, sessionStarted = true, localDowned, vitalsReady = true;
        private bool settlementPending, settlementFinalized, settlementVisible, panelOpen;
        private byte terminalSettlementPhase;
        private byte[] finalSettlementPacket;
        private bool ClientEndingReplayRequired, nativeDeathPageOwnsSettlement;
        private readonly CoopSignalState coopSignals = new CoopSignalState();
        private bool gameOverRequested, victorySettlementRequested, suppressWipeDeathAnimation;
        private byte mySlot;
        private int myFloor = 2, hostFloorCounter = 2, statsRevision, localRescueTarget = -1;
        private uint localRescueSequence;
        private float statsTimer, coopLifeSendTimer, vitalsSendTimer, rescueSendTimer, wipeHoldSeconds;
        private Guid participantId;
        private PlayerVitals localVitals = new PlayerVitals();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<int, RescueChannel> rescueChannels = new Dictionary<int, RescueChannel>();
        private readonly Dictionary<int, uint> rescueSequences = new Dictionary<int, uint>();
        private readonly List<IEnumerator> started = new List<IEnumerator>();
        private readonly List<IEnumerator> stopped = new List<IEnumerator>();
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        private int ordinaryRestores, fullTails, submissions;
        private byte submittedProfile;
        private static int checks, failures;
        private int lastDownSlot = -1;
        private bool localHeroEligible;
        private IEnumerator heroSacrificeRoutine;
        private PlayerController heroSacrificePlayer;
        private bool localCloneWaiting, clonePreparationPending, localGunSoulWaiting;
        private Vector2 localDownAnchor;
        private float localGhostSpeed;
        // The lifecycle slice calls these seams; ghost-shot behavior is outside this fixture.
        private uint receivedGhostShotSequence;
        private void ClearGhostShots(int slot = -1) { }
        private readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        private void ClearGhostCorpses() { }
        private void ReleaseMinimapMarkers() { }
        private void ClearGhostExploration() { }
        private void ReleaseGhostCorpse(int slot) { }
        private sealed class GunSoulResetPlan { }
        private struct WaitBoundary { public byte Slot; }
        private WaitBoundary reconnectWait; // This revival fixture models a running world.
        private GunSoulResetPlan gunSoulReset;
        private void ClearGunSoulReset() { gunSoulReset = null; }
        private byte terminalSettlementPhase;
        private byte[] finalSettlementPacket;
        private bool nativeDeathPageOwnsSettlement;
        private readonly List<int> coopSignals = new List<int>();
        private bool ClientEndingReplayRequired { get { return false; } }
        private bool RosterAllDead() { return false; }
        private void ApplyHostDirectedGhostWait() { }
        private void ClearGunSoulRecoveryWorld() { }
        private void ResetSequentialPastQueue() { }
        private Guid EnsureLocalIncarnation() { return Guid.Empty; }
        private object ActiveItemAnswerTable(int slot, Guid incarnation) { return null; }
        private bool EnsureActiveItemAnswerRoom(Guid incarnation, object table) { return true; }
        private uint activeItemUseOrdinal;
        private const byte ActiveItemResultExecuted = 1, ActiveItemReasonNone = 0;
        private void AnswerActiveItemUse(int slot, Guid incarnation, int item, uint ordinal, byte profile,
            byte flags, Vector2 origin, Vector2 point, byte result, byte reason) { }
        private int preparedCloneFloor = -1;
        private byte teamCloneSlot, localCloneSlot;
        private bool coopChestMode;
        private PlayerController chestRevivingPlayer;
        private IEnumerator chestRevival;
        private void ClearChestRevival() { }
        private PlayerController bossRevivingPlayer;
        private IEnumerator bossRevival;
        private void ClearBossRevival() { }
        private IEnumerator RunBossRevival(PlayerController player) { yield break; }
        private void SetCoopChestMode(bool enabled) { coopChestMode = enabled; }
        private void UpdateCoopChestMode() { }
        private IEnumerator RunChestRevival(PlayerController player, Vector2 position, bool delay) { yield break; }

        private IEnumerator RunHeroSacrifice(PlayerController player) { yield break; }
        private void ApplyHeroSacrificePause() { }
        private void ClearHeroSacrifice() { }
        private void CancelLocalClone() { }

        private bool LocalVitalsReady() { return vitalsReady; }
        private void StartCoroutine(IEnumerator routine) { started.Add(routine); }
        private void StopCoroutine(IEnumerator routine) { stopped.Add(routine); }
        private void RestoreCoopPlayerNative(PlayerController player, bool heal, bool ownsSnapshot,
            bool damage, bool collision, Color color, Action validate)
        {
            if (heal)
            {
                ordinaryRestores++;
                if (player.ForceZeroHealthState) player.healthHaver.Armor = Math.Max(2f, player.healthHaver.Armor);
                else player.healthHaver.health = Math.Min(1f, player.healthHaver.maximum);
                player.healthHaver.IsVulnerable = true;
                player.CurrentInputState = PlayerInputState.AllInput;
            }
            else fullTails++;
            player.healthHaver.PreventAllDamage = damage;
            player.ClearInputOverride("etgm-down");
        }
        private PlayerRunStats GetRunStats(int slot)
        {
            PlayerRunStats value;
            if (!runStats.TryGetValue(slot, out value)) runStats[slot] = value = new PlayerRunStats();
            return value;
        }
        private static Guid SlotId(int slot) { return new Guid("00000000-0000-0000-0000-" + (slot + 1).ToString("D12")); }
        private Guid ParticipantForSlot(int slot) { return SlotId(slot); }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        {
            byte[] identity = new byte[16];
            Array.Copy(packet, offset, identity, 0, 16);
            return new Guid(identity);
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void BroadcastRunPacket(byte[] packet) { broadcasts.Add(packet); }
        private void LogBoth(string value) { }
        private void BeginRevivalTraversalTrace() { }
        private void ClearRevivalTraversalTrace() { }
        private void RestoreCoopStatusLayer(PlayerController player) { }
        private void RecoverCoopPitFall(PlayerController player) { }
        private void ResetSettlement() { }
        private PlayerController LocalOwnerForActiveItem(PlayerItem item) { return null; }
        private bool IsManagedActiveProfile(PlayerItem item, byte profile) { return false; }
        private const byte ActiveItemResultExecuted = 1, ActiveItemReasonNone = 0;
        private uint activeItemUseOrdinal;
        private sealed class ActiveItemAnswer { }
        private Guid EnsureLocalIncarnation() { throw new InvalidOperationException("Managed host heal is outside the cookie fixture"); }
        private Dictionary<uint, ActiveItemAnswer> ActiveItemAnswerTable(int slot, Guid incarnation) { throw new InvalidOperationException(); }
        private bool EnsureActiveItemAnswerRoom(Guid incarnation, Dictionary<uint, ActiveItemAnswer> table) { throw new InvalidOperationException(); }
        private void AnswerActiveItemUse(int slot, Guid incarnation, int item, uint ordinal, byte profile, byte flags,
            Vector2 request, Vector2 applied, byte result, byte reason) { throw new InvalidOperationException(); }
        private uint SubmitActiveProfile(PlayerItem item, byte profile, Vector2 point, bool replaced = true)
        { submissions++; submittedProfile = profile; return (uint)submissions; }
        private void MarkActiveItemHealApplied(int slot, uint ordinal) { }

        private static EtgMultiplayerPlugin Endpoint(bool client = false, int slot = 0, bool robot = false)
        {
            EtgMultiplayerPlugin endpoint = new EtgMultiplayerPlugin();
            endpoint.IsClient = client;
            endpoint.hosting = !client;
            endpoint.mySlot = (byte)slot;
            endpoint.participantId = SlotId(slot);
            Instance = endpoint;
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController { ForceZeroHealthState = robot } };
            GameManager.Instance.PrimaryPlayer.healthHaver.maximum = robot ? 0f : 6f;
            GameManager.Instance.PrimaryPlayer.healthHaver.health = robot ? 0f : 6f;
            GameUIRoot.Instance = new GameUIRoot();
            for (int remote = 0; remote <= MaxPeers; remote++)
            {
                if (remote == slot) continue;
                Peer peer = new Peer { assignedSlot = remote, netPos = new Vector2(remote * 10f, 0f) };
                endpoint.peers[remote] = peer;
                endpoint.remotePlayers[remote] = peer;
            }
            return endpoint;
        }
        private void Down(int slot, int death = 1)
        {
            CoopLife life = GetCoopLife(slot);
            life.identity = SlotId(slot);
            life.deaths = death;
            life.revivedDeaths = death - 1;
            SetLifePhase(life, LifePhaseDowned, LifeReasonLethal);
            if (slot != mySlot) return;
            localDowned = true;
            localVitals.deaths = death;
            coopProtectedPlayer = GameManager.Instance.PrimaryPlayer;
            coopProtectedPlayerId = coopProtectedPlayer.GetInstanceID();
            coopProtectedPlayer.healthHaver.health = 0f;
            coopProtectedPlayer.healthHaver.Armor = 0f;
            coopProtectedPlayer.healthHaver.PreventAllDamage = true;
            coopProtectedPlayer.CurrentInputState = PlayerInputState.NoInput;
            coopProtectedPlayer.input.Add("etgm-down");
        }
        private static EtgMultiplayerPlugin FullTarget(bool robot = false)
        {
            EtgMultiplayerPlugin host = Endpoint();
            host.Down(1);
            host.CommitCoopRevival(1, 1, 0, 2, CoopRevivalKind.FriendshipCookie);
            byte[] packet = host.BuildCoopLifePacket();
            EtgMultiplayerPlugin client = Endpoint(true, 1, robot);
            client.Down(1);
            client.HandleCoopLife(packet);
            return client;
        }
        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }
        private static void Drain(IEnumerator routine) { while (routine.MoveNext()) { } }

        private static void RunTests()
        {
            EtgMultiplayerPlugin host = Endpoint();
            host.Down(1); host.Down(2); host.Down(3);
            host.remotePlayers[1].netPos = new Vector2(10f, 0f);
            host.remotePlayers[2].netPos = new Vector2(5f, 0f);
            host.remotePlayers[3].netPos = new Vector2(-5f, 0f);
            Check(host.FindCookieTarget(Vector2.zero, 0) == 2, "nearest and lower-slot tie");
            host.remotePlayers[2].floor = 3;
            Check(host.FindCookieTarget(Vector2.zero, 0) == 3, "other floor excluded");
            host.remotePlayers[2].floor = 2;
            host.remotePlayers[2].lastRx = PeerTimeout;
            Check(host.FindCookieTarget(Vector2.zero, 0) == 3, "disconnected excluded");
            host.remotePlayers[2].lastRx = 0f;
            host.remotePlayers[2].recoveryRequired = true;
            Check(host.FindCookieTarget(Vector2.zero, 0) == 3, "recovering connection excluded");
            host.remotePlayers[2].recoveryRequired = false;
            host.remotePlayers[2].hasPos = false;
            Check(host.FindCookieTarget(Vector2.zero, 0) == 3, "missing pose excluded");
            host.remotePlayers[2].hasPos = true;
            host.remotePlayers[2].lastPacketTime = Time.unscaledTime - 2f;
            Check(host.FindCookieTarget(Vector2.zero, 0) == 3, "stale pose excluded");
            host.remotePlayers[2].lastPacketTime = Time.unscaledTime;
            host.GetCoopLife(2).reason = LifeReasonMidRunWait;
            Check(host.FindCookieTarget(Vector2.zero, 0) == 3, "midrun waiting target excluded");
            host.GetCoopLife(2).reason = LifeReasonLethal;
            host.GetCoopLife(2).deaths = 0;
            Check(host.FindCookieTarget(Vector2.zero, 0) == 3, "zero death target excluded");
            host.GetCoopLife(2).deaths = 1;
            host.remotePlayers[2].netPos = new Vector2(100f, 0f);
            host.remotePlayers[3].netPos = new Vector2(200f, 0f);
            host.remotePlayers[1].netPos = new Vector2(50f, 0f);
            Check(host.FindCookieTarget(Vector2.zero, 0) == 1, "no rescue-radius or room restriction");

            host = Endpoint();
            Check(!host.IsCoopDown(1) && host.FindCookieTarget(Vector2.zero, 0) == -1, "absent life is not down");
            bool usable = true;
            HealPlayerItem cookie = new HealPlayerItem();
            Check(!FriendshipCookieCanBeUsed(cookie, GameManager.Instance.PrimaryPlayer, ref usable) && !usable, "empty cookie unusable");
            host.Down(1);
            Check(!FriendshipCookieCanBeUsed(cookie, GameManager.Instance.PrimaryPlayer, ref usable) && usable, "cookie target usable");
            Check(!ActiveItemHealPrefix(cookie, GameManager.Instance.PrimaryPlayer), "host suppresses original effect");
            Check(host.GetCoopLife(1).revival == CoopRevivalKind.FriendshipCookie && host.started.Count == 0 && host.GetRunStats(0).revives == 1, "host commits remote only");
            Check(!host.CommitCoopRevival(1, 1, 0, 2, CoopRevivalKind.FriendshipCookie), "same death cannot commit twice");

            EtgMultiplayerPlugin client = Endpoint(true, 2);
            client.Down(0);
            Check(!ActiveItemHealPrefix(cookie, GameManager.Instance.PrimaryPlayer) && client.submissions == 1
                && client.submittedProfile == ActiveProfileRevive && client.GetCoopLife(0).downed, "client submits without authoritative revival");
            Check(ActiveItemHealPrefix(new HealPlayerItem(111), GameManager.Instance.PrimaryPlayer), "other item passthrough");
            host = Endpoint();
            host.Down(0); host.Down(1);
            Check(host.ExecuteCookieRevival(Vector2.zero, 2) && host.started.Count == 1
                && host.GetCoopLife(1).downed && host.GetRunStats(2).revives == 1, "remote rescues host by host decision");
            Drain(host.started[0]);
            Check(!host.localDowned && GameManager.Instance.PrimaryPlayer.healthHaver.health == 6f, "host native tail full health");
            host = Endpoint(); host.Down(3);
            Check(host.ExecuteCookieRevival(new Vector2(29f, 0f), 2) && host.GetCoopLife(3).revival == CoopRevivalKind.FriendshipCookie
                && host.started.Count == 0, "remote rescues third peer by host decision");
            host = Endpoint(); host.Down(2); host.Down(3);
            Check(!host.ExecuteCookieRevival(Vector2.zero, 2) && host.GetCoopLife(3).downed, "down initiator cannot execute");

            host = Endpoint(); host.Down(1);
            host.CommitCoopRevival(1, 1, 0, 2, CoopRevivalKind.FriendshipCookie);
            byte[][] packets = new byte[3][];
            packets[0] = host.BuildCoopLifePacket();
            SetLifePhase(host.GetCoopLife(1), LifePhaseRecovering, LifeReasonCommitted);
            packets[1] = host.BuildCoopLifePacket();
            SetLifePhase(host.GetCoopLife(1), LifePhaseAlive, LifeReasonRecovered);
            packets[2] = host.BuildCoopLifePacket();
            foreach (byte[] packet in packets)
                Check(packet[16 + CoopLifeRecordSize + 51] == 1, "full revival survives codec");
            foreach (int[] order in new int[][] { new int[] { 0, 1, 2 }, new int[] { 0, 2, 1 }, new int[] { 1, 0, 2 },
                new int[] { 1, 2, 0 }, new int[] { 2, 0, 1 }, new int[] { 2, 1, 0 }, new int[] { 1, 2 }, new int[] { 2 } })
            {
                client = Endpoint(true, 1); client.Down(1);
                foreach (int sequence in order) client.HandleCoopLife(packets[sequence]);
                client.HandleCoopLife(packets[2]); client.ApplyLocalCoopRevival();
                Check(client.started.Count == 1, "reordered or lost first commit starts once");
                if (client.started.Count == 1) Drain(client.started[0]);
                Check(GameManager.Instance.PrimaryPlayer.healthHaver.health == 6f && !client.localDowned, "codec full health not ordinary heal");
            }
            host.ObserveCoopVitals(1, 2, true, new Vector2(10f, 0f), 10f);
            Check(host.GetCoopLife(1).revival == CoopRevivalKind.Ordinary && host.GetCoopLife(1).downed, "new death clears full revival");
            Check(host.CommitCoopRevival(1, 2, 0, 2) && host.GetCoopLife(1).revival == CoopRevivalKind.Ordinary
                && !host.CommitCoopRevival(1, 2, 0, 2, CoopRevivalKind.FriendshipCookie), "ordinary rescue wins same death");

            client = Endpoint(true, 1); client.Down(1);
            byte[] invalid = (byte[])packets[2].Clone();
            invalid[16 + CoopLifeRecordSize + 51] = 6;
            client.HandleCoopLife(invalid);
            Check(!client.hasCoopLifeRevision && client.started.Count == 0, "illegal full flag rejected at wire boundary");
            client.HandleCoopLife(packets[2]);
            Check(client.hasCoopLifeRevision, "valid original accepted after rejection");
            foreach (int mismatch in new int[] { 0, 1, 2, 3 })
            {
                client = Endpoint(true, 1); client.Down(1);
                invalid = (byte[])packets[2].Clone();
                int offset = 16 + CoopLifeRecordSize;
                if (mismatch == 0) Array.Copy(SlotId(3).ToByteArray(), 0, invalid, offset + 16, 16);
                if (mismatch == 1) client.localVitals.deaths = 2;
                if (mismatch == 2) client.myFloor = 3;
                if (mismatch == 3) { invalid[offset + 1] = LifePhaseDowned; invalid[offset + 49] = 1; }
                client.HandleCoopLife(invalid);
                Check(client.started.Count == 0 && client.localDowned, "identity death floor down mismatch " + mismatch);
            }

            foreach (bool robot in new bool[] { false, true })
            {
                client = FullTarget(robot);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (client.started.Count != 1) { Check(false, "full target start"); continue; }
                IEnumerator routine = client.started[0];
                Check(routine.MoveNext() && Equals(routine.Current, "pause") && client.localDowned
                    && !client.IsCoopDown(1) && player.IsCurrentlyCoopReviving && !player.healthHaver.IsVulnerable, "pending native pause not team down");
                client.ApplyLocalCoopRevival();
                Check(client.started.Count == 1 && player.input.Contains("revivepause"), "pending receipt does not replay");
                Check(routine.MoveNext() && Equals(routine.Current, "clip") && client.localDowned, "native clip yielded before tail");
                Check(player.healthHaver.health == player.healthHaver.maximum && player.healthHaver.Armor == (robot ? 6f : 0f), "native full values before tail");
                Check(!routine.MoveNext() && !client.localDowned && client.cookieRevival == null
                    && client.cookieRevivingPlayer == null && client.stopped.Count == 0 && player.nativeDisposals == 1, "complete native tail disposes once");
                Check(player.healthHaver.health == player.healthHaver.maximum && player.healthHaver.Armor == (robot ? 6f : 0f)
                    && client.ordinaryRestores == 0 && client.fullTails == 1, "full native tail not one-HP overwrite");
                Check(player.input.Count == 0 && player.CurrentInputState == PlayerInputState.AllInput && player.healthHaver.IsVulnerable
                    && !player.healthHaver.PreventAllDamage && client.localLifePhase == LifePhaseRecovering, "normal input damage and recovery restored");
                Check(GameUIRoot.Instance.ammoControllers[0].visible && GameUIRoot.Instance.itemControllers[0].visible
                    && !GameUIRoot.Instance.ammoControllers[1].visible && GameUIRoot.Instance.nativeCalls == 0, "cookie own HUD only");
            }
            foreach (int stage in new int[] { 1, 2 })
            foreach (bool floor in new bool[] { false, true })
            {
                client = FullTarget();
                if (client.started.Count != 1) { Check(false, "cancel target start"); continue; }
                IEnumerator routine = client.started[0];
                for (int yielded = 0; yielded < stage; yielded++) routine.MoveNext();
                if (floor) client.PrepareCoopFloorLoad(3); else client.ResetCoopSession();
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                Check(client.stopped.Count == 1 && client.stopped[0] == routine && !routine.MoveNext()
                    && player.nativeDisposals == 1 && client.cookieRevivingPlayer == null && client.cookieRevival == null, "only own coroutine canceled stage " + stage);
                Check(!player.IsCurrentlyCoopReviving && player.input.Count == 0 && !client.localDowned
                    && player.CurrentInputState == PlayerInputState.AllInput, "canceled native input cleared");
                Check(!floor || client.GetCoopLife(1).revival == CoopRevivalKind.Ordinary, "floor clears revival type");
            }
            client = FullTarget();
            IEnumerator interruptedCookie = client.started[0];
            interruptedCookie.MoveNext();
            client.ClearCookieRevival();
            Check(GameManager.Instance.PrimaryPlayer.healthHaver.IsVulnerable
                && client.cookieRevival == null && !interruptedCookie.MoveNext(), "direct cookie retirement restores vulnerability");
            client = FullTarget();
            if (client.started.Count == 1)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.throwAtTail = true;
                bool exposed = false;
                try { Drain(client.started[0]); }
                catch (InvalidOperationException) { exposed = true; }
                Check(exposed && player.nativeDisposals == 1 && client.cookieRevival == null
                    && client.cookieRevivingPlayer == null, "native error exposed with scope cleanup");
            }
            host = Endpoint(); host.Down(1);
            host.CommitCoopRevival(1, 1, 0, 2);
            byte[] ordinary = host.BuildCoopLifePacket();
            foreach (bool robot in new bool[] { false, true })
            {
                client = Endpoint(true, 1, robot); client.Down(1); client.HandleCoopLife(ordinary);
                Check(client.started.Count == 0 && client.ordinaryRestores == 1 && !client.localDowned
                    && (robot ? GameManager.Instance.PrimaryPlayer.healthHaver.Armor == 2f
                        : GameManager.Instance.PrimaryPlayer.healthHaver.health == 1f), "ordinary rescue remains one-HP or two armor");
            }

            host = Endpoint();
            PlayerController owner = GameManager.Instance.PrimaryPlayer;
            GameManager.Instance.nativeCoop = true;
            GameManager.Instance.SecondaryPlayer = new PlayerController();
            Check(CookieRevivalOtherPlayer(GameManager.Instance, owner) == GameManager.Instance.SecondaryPlayer, "other-player native passthrough");
            CookieRevivalPlayerUI(GameUIRoot.Instance, owner);
            Check(GameUIRoot.Instance.nativeCalls == 1, "UI native passthrough outside scope");
            MethodInfo other = AccessTools.Method(typeof(GameManager), "GetOtherPlayer");
            MethodInfo ui = AccessTools.Method(typeof(GameUIRoot), "ReenableCoopPlayerUI");
            CodeInstruction call = new CodeInstruction(OpCodes.Callvirt, other);
            call.labels.Add("native-label");
            List<CodeInstruction> rewritten = new List<CodeInstruction>(CookieRevivalTranspiler(new CodeInstruction[] {
                call, new CodeInstruction(OpCodes.Callvirt, other), new CodeInstruction(OpCodes.Callvirt, ui), new CodeInstruction(OpCodes.Nop, null) }));
            Check(rewritten.Count == 4 && rewritten[0].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CookieRevivalOtherPlayer"))
                && rewritten[1].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CookieRevivalOtherPlayer"))
                && rewritten[2].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CookieRevivalPlayerUI"))
                && rewritten[0].labels[0] == "native-label" && rewritten[3].opcode == OpCodes.Nop, "synthetic native callsite rewrite preserves labels");
        }
        public static void Main()
        {
            try { RunTests(); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL harness " + error.GetType().Name + " " + error.Message); }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            Environment.ExitCode = failures == 0 ? 0 : 1;
        }
    }
}
