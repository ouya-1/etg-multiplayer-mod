using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { value.destroyed = true; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static float Distance(Vector2 first, Vector2 second)
        {
            float horizontal = first.x - second.x, vertical = first.y - second.y;
            return (float)Math.Sqrt(horizontal * horizontal + vertical * vertical);
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth)
        { x = horizontal; y = vertical; z = depth; }
    }
    public static class Coordinates
    {
        public static Vector2 XY(this Vector3 point) { return new Vector2(point.x, point.y); }
        public static IntVector2 ToIntVector2(this Vector2 point, VectorConversions conversion)
        { return new IntVector2((int)Math.Floor(point.x), (int)Math.Floor(point.y)); }
    }
    public class Transform { public Vector3 position; }
    public class GameObject : Object
    {
        public readonly tk2dSpriteAnimator animator = new tk2dSpriteAnimator();
        public T GetComponent<T>() where T : class { return animator as T; }
    }
    public static class Time { public static float unscaledTime; }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}
public enum VectorConversions { Floor }
public enum ColliderType { Ground }
public enum PlayerInputState { AllInput, NoInput }
public enum ContinuousBehaviorResult { Continue, Finished }
public enum TrackedStats { TIMES_HIT_WITH_THE_GRIPPY }
public class Sprite { public float HeightOffGround; }
public class tk2dSpriteAnimationFrame { public string eventInfo; }
public class tk2dSpriteAnimationClip
{
    public string eventInfo = "hit";
    public tk2dSpriteAnimationFrame GetFrame(int frame) { return new tk2dSpriteAnimationFrame { eventInfo = eventInfo }; }
}
public class tk2dSpriteAnimator
{
    public bool enabled = true;
    public float elapsed;
    public void UpdateAnimation(float delta) { elapsed += delta; }
}
public class AIAnimator
{
    public bool enabled = true;
    public string lastAnimation;
    public tk2dSpriteAnimator spriteAnimator;
    public int updates;
    public void PlayUntilFinished(string animation) { lastAnimation = animation; }
    public void UpdateAnimation(float delta) { spriteAnimator.UpdateAnimation(delta); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update() { updates++; }
}
public class SpeculativeRigidbody
{
    public Vector2 Center, Velocity;
    public Vector2 GetUnitCenter(ColliderType collider) { return Center; }
}
public class BehaviorSpeculator
{
    public bool interrupted;
    public void InterruptAndDisable() { interrupted = true; }
}
public class AIActor
{
    public RoomHandler ParentRoom;
    public SpeculativeRigidbody TargetRigidbody;
    public readonly GameObject gameObject = new GameObject();
    public readonly GameObject ShadowObject = new GameObject();
    public readonly Sprite sprite = new Sprite();
    public readonly tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public readonly AIAnimator aiAnimator = new AIAnimator();
    public readonly BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public int safeMoves;
    public AIActor() { aiAnimator.spriteAnimator = spriteAnimator; }
    public void MoveToSafeSpot(float duration) { safeMoves++; }
}
public class GripMasterController
{
    public AIActor aiActor;
    public int attacks;
    public void OnAttack() { attacks++; }
    public int updates;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update() { updates++; }
}
public abstract class BehaviorBase { protected AIActor m_aiActor; }
public class GripMasterBehavior : BehaviorBase
{
    public enum State { Idle, Tell, Grab, Miss }
    private State m_state = State.Grab;
    private bool m_sentPlayerBack;
    private bool m_hasHit;
    private Vector2 m_targetPosition = new Vector2(20f, 0f);
    private GripMasterController m_gripMasterController;
    public int RoomsToSendBackward = 2;
    public string MissAnim = "grab_miss";
    public int blanks;
    public int originalCalls, updates;
    public GripMasterBehavior(AIActor actor)
    {
        m_aiActor = actor;
        m_gripMasterController = new GripMasterController { aiActor = actor };
    }
    public State CurrentState { get { return m_state; } }
    public bool SentBack { get { return m_sentPlayerBack; } }
    public GripMasterController Controller { get { return m_gripMasterController; } }
    public void ForceBlank(float radius = 5f, float duration = 0.65f) { blanks++; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AnimationEventTriggered(tk2dSpriteAnimator animator, tk2dSpriteAnimationClip clip, int frameNo)
    {
        originalCalls++;
        if (!m_hasHit && m_state == State.Grab && clip.GetFrame(frameNo).eventInfo == "hit")
        {
            m_hasHit = true;
            m_gripMasterController.OnAttack();
            m_state = State.Miss;
        }
    }
    public void Fire(string eventInfo)
    { AnimationEventTriggered(m_aiActor.spriteAnimator, new tk2dSpriteAnimationClip { eventInfo = eventInfo }, 34); }
    private IEnumerator ForceAnimateCR(PlayerController player)
    {
        float elapsed = 0f;
        while (elapsed < 3.9f)
        {
            elapsed += GameManager.INVARIANT_DELTA_TIME;
            m_aiActor.aiAnimator.UpdateAnimation(GameManager.INVARIANT_DELTA_TIME);
            m_aiActor.ShadowObject.animator.UpdateAnimation(GameManager.INVARIANT_DELTA_TIME);
            yield return null;
        }
        m_aiActor.behaviorSpeculator.InterruptAndDisable();
        UnityEngine.Object.Destroy(m_aiActor.gameObject);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public ContinuousBehaviorResult ContinuousUpdate() { updates++; return ContinuousBehaviorResult.Continue; }
}
public class CameraController
{
    public bool ManualControl;
    public Vector3 OverridePosition;
    public void SetManualControl(bool manual, bool lerp) { ManualControl = manual; }
}
public class KnockbackDoer
{
    public int calls;
    public void TriggerTemporaryKnockbackInvulnerability(float duration) { calls++; }
}
public class Projectile
{
    public readonly Transform transform = new Transform();
    private void DieInAir() { }
}
public class Pixelator
{
    public static readonly Pixelator Instance = new Pixelator();
    public void LerpToLetterbox(float size, float duration) { }
    public void FadeToBlack(float duration, bool reverse) { }
}
public class PlayerController
{
    public enum EscapeSealedRoomStyle { GRIP_MASTER, NONE }
    public bool vulnerable = true, falling, ghost, ethereal;
    public bool CanBeGrabbed { get { return vulnerable && !falling && !ghost && !ethereal; } }
    public RoomHandler CurrentRoom;
    public PlayerInputState CurrentInputState;
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly KnockbackDoer knockbackDoer = new KnockbackDoer();
    public int respawns, stopped, otherPlayersMoved;
    public bool healed, bodyVisible = true, gunVisible = true, handVisible = true;
    public EscapeSealedRoomStyle lastStyle;
    public bool lastReset;
    public RoomHandler lastDestination;
    public IEnumerator Scheduled;
    private RoomHandler GetPreviousRoom(RoomHandler origin)
    { return origin.connectedRooms.Count > 0 ? origin.connectedRooms[0] : GameManager.Instance.Dungeon.data.Entrance; }
    public void RespawnInPreviousRoom(bool fullHeal, EscapeSealedRoomStyle style, bool reset, RoomHandler destination)
    {
        respawns++;
        healed = fullHeal;
        lastStyle = style;
        lastReset = reset;
        lastDestination = destination;
        IEnumerator routine = HandleResetAndRespawn_CR(destination, CurrentRoom, fullHeal, style);
        EtgMultiplayer.EtgMultiplayerPlugin.GripMasterRespawnPostfix(this, style, ref routine);
        Scheduled = routine;
    }
    private IEnumerator HandleResetAndRespawn_CR(RoomHandler destination, RoomHandler origin,
        bool fullHeal, EscapeSealedRoomStyle style)
    {
        CurrentInputState = PlayerInputState.NoInput;
        bodyVisible = false;
        GameManager.Instance.IsPaused = true;
        GameManager.Instance.MainCameraController.SetManualControl(true, false);
        yield return null;
        CurrentRoom = destination;
        if (EtgMultiplayer.EtgMultiplayerPlugin.GripMasterRespawnGameType(GameManager.Instance)
            == GameManager.GameType.COOP_2_PLAYER) otherPlayersMoved++;
        yield return null;
        bodyVisible = true;
        CurrentInputState = PlayerInputState.AllInput;
        GameManager.Instance.ForceUnpause();
        if (EtgMultiplayer.EtgMultiplayerPlugin.GripMasterRoomResetPrefix(origin)) origin.ResetPredefinedRoomLikeDarkSouls();
    }
    public void StopCoroutine(IEnumerator routine) { stopped++; Scheduled = null; }
    public void ToggleGunRenderers(bool visible, string source) { gunVisible = visible; }
    public void ToggleHandRenderers(bool visible, string source) { handVisible = visible; }
    public void ToggleRenderer(bool visible, string source) { bodyVisible = visible; }
}
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public static float INVARIANT_DELTA_TIME = 0.1f;
    public PlayerController PrimaryPlayer;
    public readonly Dungeon Dungeon = new Dungeon();
    public readonly CameraController MainCameraController = new CameraController();
    public bool IsPaused, PreventPausing;
    public GameType CurrentGameType { get; set; }
    public void ForceUnpause() { IsPaused = false; }
}
public class GameStatsManager
{
    public static readonly GameStatsManager Instance = new GameStatsManager();
    public int hits;
    public void RegisterStatChange(TrackedStats stat, float count) { hits += (int)count; }
}
public static class BraveUtility
{
    public static T RandomElement<T>(List<T> values) { return values[0]; }
}
namespace Dungeonator
{
    public class RoomArea
    {
        public IntVector2 basePosition;
        public bool IsProceduralRoom;
        public object proceduralCells;
    }
    public class RoomHandler
    {
        public enum ActiveEnemyType { RoomClear }
        public readonly RoomArea area = new RoomArea();
        public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public readonly List<RoomHandler> dependencies = new List<RoomHandler>();
        public List<RoomHandler> DarkSoulsRoomResetDependencies { get { return dependencies; } }
        public bool hasEverBeenVisited = true, EverHadEnemies = true, activeEnemies = true;
        public int distanceFromEntrance, resets;
        public bool HasActiveEnemies(ActiveEnemyType type) { return activeEnemies; }
        public void ResetPredefinedRoomLikeDarkSouls()
        {
            if (!EtgMultiplayer.EtgMultiplayerPlugin.GripMasterRoomResetPrefix(this)) return;
            resets++;
            foreach (RoomHandler dependency in dependencies) dependency.ResetPredefinedRoomLikeDarkSouls();
        }
    }
    public class DungeonData
    {
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();
        public RoomHandler Entrance;
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position)
        { return rooms.Find(room => room.area.basePosition.x == position.x && room.area.basePosition.y == position.y); }
    }
    public class Dungeon { public readonly DungeonData data = new DungeonData(); }
}

namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0x4D475445; }
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int Value;
        public bool Equals(PeerHandle other) { return Value == other.Value; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return Value; }
    }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = 164;
        private const float PeerTimeout = 8f;
        private bool hosting, IsClient, sessionStarted = true;
        private byte mySlot;
        private PeerHandle manualPeer = new PeerHandle { Value = 1 };
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private sealed class EnemyState { internal AIActor actor; }
        private sealed class Peer { internal PeerHandle handle; internal RoomHandler room; }
        private RoomHandler ResolveRemoteRoom(Peer player) { return player.room; }
        private static int NetworkRoomKey(IntVector2 position) { return (position.x << 16) | (position.y & 65535); }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static RoomHandler Room(int coordinate, int depth)
        {
            RoomHandler room = new RoomHandler { distanceFromEntrance = depth };
            room.area.basePosition = new IntVector2(coordinate, 0);
            return room;
        }
        private static EtgMultiplayerPlugin Client(RoomHandler origin)
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            Instance = client;
            GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = origin };
            GameManager.Instance.PrimaryPlayer.specRigidbody.Center = new Vector2(20f, 0f);
            return client;
        }
        private static GripMasterBanishEvent Last(EtgMultiplayerPlugin plugin)
        {
            GripMasterBanishEvent message;
            GripMasterBanishWire.TryRead(plugin.sent[plugin.sent.Count - 1], ProtocolRevision, out message);
            return message;
        }
        private static void Receive(EtgMultiplayerPlugin plugin, GripMasterBanishEvent message, int sender)
        {
            Instance = plugin;
            GripMasterBanishEvent decoded;
            if (GripMasterBanishWire.TryRead(GripMasterBanishWire.Build(ProtocolRevision, message), ProtocolRevision, out decoded))
                plugin.HandleGripMasterBanish(decoded, sender);
        }
        private static GripMasterBehavior Capture(EtgMultiplayerPlugin host, RoomHandler origin,
            out AIActor actor, out GripMasterController controller)
        {
            Instance = host;
            SpeculativeRigidbody body = new SpeculativeRigidbody { Center = new Vector2(20f, 0f) };
            actor = new AIActor { ParentRoom = origin, TargetRigidbody = body };
            controller = new GripMasterController { aiActor = actor };
            GripMasterBehavior behavior = new GripMasterBehavior(actor);
            host.remoteTargetBodies[1] = body;
            host.enemyStates[77] = new EnemyState { actor = actor };
            Peer owner = new Peer { handle = new PeerHandle { Value = 2 }, room = origin };
            host.remotePlayers[1] = owner;
            host.peers[owner.handle] = owner;
            bool hit = false;
            GripMasterBehavior.State state = GripMasterBehavior.State.Grab;
            bool original = GripMasterHitPrefix(behavior, new tk2dSpriteAnimationClip(), 34,
                actor, controller, body.Center, ref hit, ref state);
            Check(!original && hit && controller.attacks == 1 && behavior.blanks == 1
                && actor.safeMoves == 1 && Last(host).Kind == GripMasterBanishKind.Offer,
                "remote Grab hit preserves one attack/blank/move and sends actual offer");
            int before = host.sent.Count;
            original = GripMasterHitPrefix(behavior, new tk2dSpriteAnimationClip(), 34,
                actor, controller, body.Center, ref hit, ref state);
            Check(original && host.sent.Count == before, "already-hit cannot send duplicate offer");
            Check(actor.aiAnimator.enabled && !actor.spriteAnimator.enabled
                && !GripMasterAnimationUpdatePrefix(actor.aiAnimator),
                "freeze automatic animation without disabling native completion callbacks");
            Check(!GripMasterControllerUpdatePrefix(controller), "pending controller cannot become enemy or kill itself before acknowledgement");
            return behavior;
        }
        private static void TestWire()
        {
            foreach (GripMasterBanishKind kind in Enum.GetValues(typeof(GripMasterBanishKind)))
            {
                GripMasterBanishEvent expected = new GripMasterBanishEvent(kind, 3, 9, 77, -2, 4, 2.5f, -4f);
                GripMasterBanishEvent decoded;
                byte[] packet = GripMasterBanishWire.Build(ProtocolRevision, expected);
                Check(GripMasterBanishWire.TryRead(packet, ProtocolRevision, out decoded)
                    && decoded.Kind == kind && decoded.Slot == 3 && decoded.Attempt == 9
                    && decoded.Enemy == 77 && decoded.Origin == -2 && decoded.Destination == 4
                    && decoded.HitX == 2.5f && decoded.HitY == -4f, "wire roundtrip " + kind);
            }
            GripMasterBanishEvent valid = new GripMasterBanishEvent(GripMasterBanishKind.Offer, 1, 1, 1, 0, 0, 0f, 0f);
            GripMasterBanishEvent rejected;
            foreach (int offset in new int[] { 0, 4, 5, 6, 7, 8, 12, 24, 28 })
            {
                byte[] packet = GripMasterBanishWire.Build(ProtocolRevision, valid);
                if (offset == 24 || offset == 28) Array.Copy(BitConverter.GetBytes(float.NaN), 0, packet, offset, 4);
                else if (offset == 12) Array.Copy(BitConverter.GetBytes(-1), 0, packet, offset, 4);
                else packet[offset] = 0;
                Check(!GripMasterBanishWire.TryRead(packet, ProtocolRevision, out rejected), "reject boundary field " + offset);
            }
            Check(!GripMasterBanishWire.TryRead(null, ProtocolRevision, out rejected)
                && !GripMasterBanishWire.TryRead(new byte[31], ProtocolRevision, out rejected), "reject bad shape");
            GripMasterBanishEvent zeroEnemy = new GripMasterBanishEvent(GripMasterBanishKind.Offer, 1, 1, 0, 0, 0, 0f, 0f);
            Check(GripMasterBanishWire.TryRead(GripMasterBanishWire.Build(ProtocolRevision, zeroEnemy),
                ProtocolRevision, out rejected) && rejected.Enemy == 0, "zero enemy identity remains valid");
        }
        private static void TestOwnerEligibility(RoomHandler origin)
        {
            for (int mode = 0; mode < 6; mode++)
            {
                EtgMultiplayerPlugin client = Client(origin);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (mode == 0) player.vulnerable = false;
                if (mode == 1) player.falling = true;
                if (mode == 2) player.ghost = true;
                if (mode == 3) player.ethereal = true;
                if (mode == 4) player.specRigidbody.Center = new Vector2(21f, 0f);
                if (mode == 5) player.CurrentRoom = Room(99, 9);
                GripMasterBanishEvent offer = new GripMasterBanishEvent(GripMasterBanishKind.Offer,
                    1, 1, 77, NetworkRoomKey(origin.area.basePosition), 0, 20f, 0f);
                Receive(client, offer, 0);
                Check(Last(client).Kind == GripMasterBanishKind.Rejected && player.respawns == 0
                    && player.CurrentInputState == PlayerInputState.AllInput, "owner native rejection " + mode);
                if (mode < 4) { player.vulnerable = true; player.falling = player.ghost = player.ethereal = false; }
                Receive(client, offer, 0);
                Check(Last(client).Kind == GripMasterBanishKind.Rejected, "duplicate cannot re-evaluate rejected attempt " + mode);
            }
        }
        private static void TestNativeMiss(RoomHandler origin)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            Instance = host;
            AIActor actor = new AIActor { ParentRoom = origin, TargetRigidbody = new SpeculativeRigidbody() };
            GripMasterBehavior behavior = new GripMasterBehavior(actor);
            GripMasterController controller = new GripMasterController();
            bool hit = false;
            foreach (GripMasterBehavior.State stateValue in new GripMasterBehavior.State[] {
                GripMasterBehavior.State.Grab, GripMasterBehavior.State.Tell, GripMasterBehavior.State.Miss })
            {
                GripMasterBehavior.State state = stateValue;
                bool original = GripMasterHitPrefix(behavior, new tk2dSpriteAnimationClip(), 34,
                    actor, controller, new Vector2(), ref hit, ref state);
                Check(original && !hit && host.sent.Count == 0, "native/local path untouched " + stateValue);
            }
        }
        private static void TestClosedChain(RoomHandler origin, RoomHandler middle, RoomHandler destination)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            AIActor actor;
            GripMasterController controller;
            GripMasterBehavior behavior = Capture(host, origin, out actor, out controller);
            GripMasterBanishEvent offer = Last(host);
            EtgMultiplayerPlugin client = Client(origin);
            Receive(client, offer, 2);
            Check(client.sent.Count == 0, "only host can offer owner result");
            Receive(client, offer, 0);
            PlayerController owner = GameManager.Instance.PrimaryPlayer;
            GripMasterBanishEvent accepted = Last(client);
            Check(accepted.Kind == GripMasterBanishKind.Accepted && owner.respawns == 0
                && owner.CurrentInputState == PlayerInputState.NoInput, "accept reserves actual owner, no premature warp");
            Receive(host, accepted, 2);
            Check(host.remoteGripMasterBanishes[offer.Attempt].Message.Kind == GripMasterBanishKind.Offer,
                "wrong owner cannot commit");
            Receive(host, accepted, 1);
            Check(host.remoteGripMasterBanishes[offer.Attempt].Message.Kind == GripMasterBanishKind.Commit,
                "accepted owner chooses host backwards route");
            Instance = host;
            GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = origin };
            host.TickGripMasterBanish();
            GripMasterBanishEvent commit = Last(host);
            Check(commit.Kind == GripMasterBanishKind.Commit
                && commit.Destination == NetworkRoomKey(destination.area.basePosition)
                && origin.resets == 0 && middle.resets == 1, "host queues occupied origin and resets empty intermediate");
            Instance = client;
            GameManager.Instance.PrimaryPlayer = owner;
            Receive(client, commit, 0);
            Receive(client, commit, 0);
            Check(owner.respawns == 1 && !owner.healed && owner.lastReset
                && owner.lastStyle == PlayerController.EscapeSealedRoomStyle.GRIP_MASTER
                && owner.lastDestination == destination && !behavior.SentBack,
                "one native GRIP_MASTER call, no heal, no fake successful retirement");
            int replies = client.sent.Count;
            while (owner.Scheduled.MoveNext())
                Check(client.sent.Count == replies, "no Applied during native yields");
            GripMasterBanishEvent applied = Last(client);
            Check(applied.Kind == GripMasterBanishKind.Applied && owner.CurrentRoom == destination
                && owner.bodyVisible && owner.CurrentInputState == PlayerInputState.AllInput
                && !GameManager.Instance.MainCameraController.ManualControl && owner.otherPlayersMoved == 0
                && !GameManager.Instance.IsPaused && origin.resets == 0,
                "native endpoint restores owner and camera, blocks client reset and other-player coop warp");
            Receive(client, commit, 0);
            Check(owner.respawns == 1 && Last(client).Kind == GripMasterBanishKind.Applied,
                "duplicate commit after completion returns Applied without respawn");
            Instance = host;
            GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = origin };
            for (int frame = 0; frame < 45; frame++) host.TickGripMasterBanish();
            Check(!actor.gameObject.destroyed && !behavior.SentBack, "3.9 seconds alone cannot retire without Applied");
            Receive(host, applied, 1);
            Check(behavior.SentBack, "only actual completion acknowledgement sets sent-back");
            host.remotePlayers[1].room = destination;
            host.TickGripMasterBanish();
            Check(actor.gameObject.destroyed && actor.behaviorSpeculator.interrupted && origin.resets == 0
                && Last(host).Kind == GripMasterBanishKind.Closed,
                "confirmed native ForceAnimateCR retires without forced damage, preserves host occupied room");
            GameManager.Instance.PrimaryPlayer.CurrentRoom = destination;
            host.TickGripMasterBanish();
            Check(origin.resets == 1, "origin resets when remaining occupant leaves");
            Receive(client, Last(host), 0);
            Check(client.ownedGripMasterBanish.Reply == null, "Closed stops owner retransmit");
        }
        private static void TestRejectAndClear(RoomHandler origin)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            AIActor actor;
            GripMasterController controller;
            GripMasterBehavior behavior = Capture(host, origin, out actor, out controller);
            Receive(host, Last(host).WithKind(GripMasterBanishKind.Rejected), 1);
            Check(actor.aiAnimator.enabled && actor.spriteAnimator.enabled && actor.ShadowObject.animator.enabled
                && actor.aiAnimator.lastAnimation == "grab_miss" && behavior.CurrentState == GripMasterBehavior.State.Miss
                && !behavior.SentBack && !actor.gameObject.destroyed, "owner rejection runs true Miss, not fake success");
            host = new EtgMultiplayerPlugin { hosting = true };
            behavior = Capture(host, origin, out actor, out controller);
            GripMasterBanishEvent offer = Last(host);
            EtgMultiplayerPlugin client = Client(origin);
            Receive(client, offer, 0);
            client.ClearGripMasterBanish();
            Check(GameManager.Instance.PrimaryPlayer.CurrentInputState == PlayerInputState.AllInput,
                "session cleanup releases accepted owner input");
            Receive(client, offer, 0);
            Receive(client, offer.WithKind(GripMasterBanishKind.Commit), 0);
            GameManager.Instance.PrimaryPlayer.Scheduled.MoveNext();
            client.ClearGripMasterBanish();
            Check(GameManager.Instance.PrimaryPlayer.stopped == 1 && GameManager.Instance.PrimaryPlayer.bodyVisible
                && GameManager.Instance.PrimaryPlayer.CurrentInputState == PlayerInputState.AllInput
                && !GameManager.Instance.MainCameraController.ManualControl && !GameManager.Instance.IsPaused,
                "active cleanup cancels owned coroutine and restores native locks");
            client = Client(origin);
            Receive(client, offer, 0);
            Receive(client, offer.WithKind(GripMasterBanishKind.Commit), 0);
            PlayerController cancelledPlayer = GameManager.Instance.PrimaryPlayer;
            cancelledPlayer.Scheduled.MoveNext();
            Receive(client, offer.WithKind(GripMasterBanishKind.Cancel), 0);
            Check(cancelledPlayer.stopped == 1 && cancelledPlayer.Scheduled == null
                && cancelledPlayer.bodyVisible && cancelledPlayer.gunVisible && cancelledPlayer.handVisible
                && cancelledPlayer.CurrentInputState == PlayerInputState.AllInput
                && !GameManager.Instance.MainCameraController.ManualControl && !GameManager.Instance.IsPaused,
                "Cancel after Commit stops the running owner routine and restores native presentation and input");
            int sentAfterCancel = client.sent.Count;
            Time.unscaledTime += 0.3f;
            client.TickGripMasterBanish();
            Check(client.ownedGripMasterBanish.Finished && client.ownedGripMasterBanish.Reply == null
                && client.sent.Count == sentAfterCancel,
                "cancelled owner cannot later publish Applied from an abandoned coroutine");
            Instance = host;
            host.ClearGripMasterBanish();
            Check(actor.aiAnimator.enabled && host.remoteGripMasterBanishes.Count == 0
                && host.gripMasterRoomResets.Count == 0, "host cleanup releases pending animation and floor state");
        }
        private static void TestScopedConsumer(RoomHandler origin, RoomHandler destination, RoomHandler unrelated)
        {
            EtgMultiplayerPlugin client = Client(origin);
            client.ownedGripMasterBanish = new OwnedGripMasterBanish { Origin = origin, Destination = destination };
            client.advancingGripMasterRespawn = client.ownedGripMasterBanish;
            Projectile projectile = new Projectile();
            projectile.transform.position = new Vector3(unrelated.area.basePosition.x, 0f, 0f);
            Check(!GripMasterProjectileClearPrefix(projectile), "native final clear cannot erase unrelated room bullets");
            projectile.transform.position = new Vector3(origin.area.basePosition.x, 0f, 0f);
            Check(GripMasterProjectileClearPrefix(projectile), "native final clear retains victim-room cleanup");
            client.advancingGripMasterRespawn = null;
            Check(GripMasterProjectileClearPrefix(projectile) && GripMasterRoomResetPrefix(origin)
                && GripMasterRespawnGameType(GameManager.Instance) == GameManager.GameType.COOP_2_PLAYER,
                "outside owned MoveNext native consumers unchanged");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType");
            List<CodeInstruction> native = new List<CodeInstruction> {
                new CodeInstruction(OpCodes.Nop), new CodeInstruction(OpCodes.Callvirt, getter),
                new CodeInstruction(OpCodes.Callvirt, getter), new CodeInstruction(OpCodes.Ret)
            };
            List<CodeInstruction> adapted = new List<CodeInstruction>(GripMasterRespawnTranspiler(native));
            Check(adapted.Count == 4 && adapted[0].opcode == OpCodes.Nop && adapted[3].opcode == OpCodes.Ret
                && ((MethodInfo)adapted[1].operand).Name == "GripMasterRespawnGameType"
                && ((MethodInfo)adapted[2].operand).Name == "GripMasterRespawnGameType",
                "iterator transpiler only substitutes game-type getter, preserves body");
        }
        private static void TestTimeoutAndDependencies(RoomHandler origin, RoomHandler destination, RoomHandler unrelated)
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            AIActor actor;
            GripMasterController controller;
            GripMasterBehavior behavior = Capture(host, origin, out actor, out controller);
            GripMasterBanishEvent offer = Last(host);
            EtgMultiplayerPlugin client = Client(origin);
            Receive(client, offer, 0);
            Time.unscaledTime = 8f;
            Instance = host;
            host.TickGripMasterBanish();
            Check(host.remoteGripMasterBanishes.Count == 0 && actor.spriteAnimator.enabled
                && !behavior.SentBack && Last(host).Kind == GripMasterBanishKind.Cancel,
                "existing peer timeout cancels offer, releases animation without success");
            Receive(client, Last(host), 0);
            Check(GameManager.Instance.PrimaryPlayer.CurrentInputState == PlayerInputState.AllInput
                && client.ownedGripMasterBanish.Finished && client.ownedGripMasterBanish.Reply == null,
                "cancel releases reserved owner input");
            host.remoteGripMasterBanishes.Clear();
            host.remotePlayers.Clear();
            origin.dependencies.Add(unrelated);
            origin.resets = unrelated.resets = 0;
            host.gripMasterRoomResets[origin] = true;
            Instance = host;
            GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = origin };
            host.TickGripMasterBanish();
            Check(origin.resets == 0 && host.gripMasterRoomResets.ContainsKey(origin),
                "occupied root reset retains work without resetting occupant");
            GameManager.Instance.PrimaryPlayer.CurrentRoom = destination;
            host.remotePlayers[2] = new Peer { room = unrelated };
            host.TickGripMasterBanish();
            Check(origin.resets == 1 && unrelated.resets == 0
                && host.gripMasterRoomResets.ContainsKey(unrelated),
                "native dependency reset also defers occupied remote room");
            host.remotePlayers[2].room = destination;
            host.TickGripMasterBanish();
            Check(unrelated.resets == 1, "deferred dependency resets after final occupant leaves");
        }
        private static void TestInstalledCapture(RoomHandler origin)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            Instance = host;
            AIActor actor = new AIActor { ParentRoom = origin, TargetRigidbody = new SpeculativeRigidbody() };
            GripMasterBehavior native = new GripMasterBehavior(actor);
            Peer peer = new Peer { handle = new PeerHandle { Value = 3 }, room = origin };
            host.remotePlayers[1] = peer;
            host.peers[peer.handle] = peer;
            host.remoteTargetBodies[1] = actor.TargetRigidbody;
            host.enemyStates[77] = new EnemyState { actor = actor };
            Harmony harmony = new Harmony("etgm452.offline.stub.capture");
            Console.WriteLine("INSTALLING GRIPMASTER STUB HOOKS");
            host.InstallGripMasterBanishHooks(harmony);
            native.Fire("hit");
            Check(host.sent.Count == 1 && Last(host).Kind == GripMasterBanishKind.Offer
                && native.originalCalls == 0 && native.Controller.attacks == 1,
                "actual installed Harmony event hook reaches product offer sender, not names-only");
            native.ContinuousUpdate();
            native.Controller.Update();
            actor.aiAnimator.Update();
            Check(native.updates == 0 && native.Controller.updates == 0 && actor.aiAnimator.updates == 0,
                "actual installed pending hooks hold behavior/controller/automatic animation");
            native.Fire("hit");
            Check(host.sent.Count == 1 && native.Controller.attacks == 1,
                "installed already-hit native path cannot duplicate network grab");
            native.Fire("lift");
            Check(native.originalCalls == 2, "installed non-hit event preserves original method body");
            host.ClearGripMasterBanish();
            harmony.UnpatchSelf();
        }
        private static int Run()
        {
            GameManager.Instance = new GameManager { CurrentGameType = GameManager.GameType.COOP_2_PLAYER };
            RoomHandler origin = Room(20, 3), middle = Room(10, 2), destination = Room(0, 1), unrelated = Room(50, 4);
            origin.connectedRooms.Add(middle);
            middle.connectedRooms.Add(destination);
            GameManager.Instance.Dungeon.data.rooms.AddRange(new RoomHandler[] { origin, middle, destination, unrelated });
            GameManager.Instance.Dungeon.data.Entrance = destination;
            TestWire();
            TestOwnerEligibility(origin);
            TestNativeMiss(origin);
            TestClosedChain(origin, middle, destination);
            TestRejectAndClear(origin);
            TestScopedConsumer(origin, destination, unrelated);
            TestTimeoutAndDependencies(origin, destination, unrelated);
            TestInstalledCapture(origin);
            Console.WriteLine("GRIPMASTER_BANISH_PRODUCT checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false productSourceExecuted=true");
            return failures == 0 ? 0 : 1;
        }
        public static int Main()
        {
            try { return Run(); }
            catch (Exception error)
            {
                while (error != null)
                {
                    Console.WriteLine("ERROR " + error.GetType().FullName + ": " + error.Message);
                    error = error.InnerException;
                }
                return 1;
            }
        }
    }
}
