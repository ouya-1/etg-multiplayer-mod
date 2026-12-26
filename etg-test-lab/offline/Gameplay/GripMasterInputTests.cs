using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

namespace HarmonyLib
{
    public class CodeInstruction
    {
        public object operand;
        public OpCode opcode;
        public List<object> labels, blocks;
        public CodeInstruction() { }
        public CodeInstruction(CodeInstruction source) { throw new NotSupportedException(); }
        public CodeInstruction(OpCode code, object value = null) { throw new NotSupportedException(); }
        public bool Calls(MethodInfo method) { throw new NotSupportedException(); }
    }
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
        public static MethodInfo PropertyGetter(Type type, string name) { return type.GetProperty(name).GetGetMethod(); }
        public static MethodInfo PropertySetter(Type type, string name) { return type.GetProperty(name).GetSetMethod(); }
    }
}
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public struct Vector3
    {
        public float x;
        public static bool operator ==(Vector3 left, Vector3 right) { return left.x == right.x; }
        public static bool operator !=(Vector3 left, Vector3 right) { return !(left == right); }
    }
    public struct Vector2
    {
        public RoomHandler GetAbsoluteRoom() { throw new NotSupportedException(); }
        public float x, y;
        public static Vector2 zero;
        public Vector2(float left, float bottom) { x = left; y = bottom; }
        public static float Distance(Vector2 first, Vector2 second)
        {
            return (float)Math.Sqrt(Math.Pow(first.x - second.x, 2) + Math.Pow(first.y - second.y, 2));
        }
    }
}
public struct IntVector2 { public int x, y; }
public enum ColliderType { Ground }
public enum PlayerInputState { AllInput, NoMovement, NoInput }
public enum TrackedStats { TIMES_HIT_WITH_THE_GRIPPY }
public class SpeculativeRigidbody
{
    public Vector2 Velocity, center;
    public Vector2 GetUnitCenter(ColliderType type) { return center; }
}
public class CameraController
{
    public bool ManualControl;
    public Vector3 OverridePosition;
    public int writes;
    public void SetManualControl(bool manual, bool lerp) { writes++; ManualControl = manual; }
}
namespace Dungeonator
{
    public class RoomHandler
    {
        public enum ActiveEnemyType { RoomClear }
        public RoomHandler area { get { return this; } }
        public IntVector2 basePosition;
        public bool hasEverBeenVisited = true, IsSealed = true, IsProceduralRoom, EverHadEnemies = true;
        public object proceduralCells;
        public int distanceFromEntrance, resets;
        public List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public List<RoomHandler> DarkSoulsRoomResetDependencies;
        public void UnsealRoom() { IsSealed = false; }
        public bool HasActiveEnemies(ActiveEnemyType type) { return IsSealed; }
        public void ResetPredefinedRoomLikeDarkSouls() { resets++; }
    }
}
public class Projectile
{
    public readonly Projectile transform, position;
    readonly RoomHandler room;
    public int deaths;
    public Projectile(RoomHandler room) { this.room = room; transform = position = this; }
    public RoomHandler GetAbsoluteRoom() { return room; }
    public void DieInAir() { deaths++; }
}
public static class StaticReferenceManager
{
    public static System.Collections.ObjectModel.ReadOnlyCollection<Projectile> AllProjectiles { get; set; }
}
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public GameType CurrentGameType { get; set; }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public const float INVARIANT_DELTA_TIME = 0.1f;
    public PlayerController PrimaryPlayer = new PlayerController();
    public CameraController MainCameraController = new CameraController();
    public GameManager Dungeon { get { return this; } }
    public GameManager data { get { return this; } }
    public List<RoomHandler> rooms = new List<RoomHandler>();
    public RoomHandler Entrance;
    public bool PreventPausing, paused;
    public void ForceUnpause() { paused = false; }
}
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public float hits;
    public void RegisterStatChange(TrackedStats stat, float amount) { hits += amount; }
}
public class Pixelator
{
    public static bool HasInstance;
    public static Pixelator Instance;
    public void LerpToLetterbox(float time, float value) { throw new NotSupportedException(); }
    public void FadeToBlack(float time, bool reverse) { throw new NotSupportedException(); }
}
public class PlayerController
{
    public enum EscapeSealedRoomStyle { GRIP_MASTER, TELEPORTER, ESCAPE_SPIN }
    public RoomHandler CurrentRoom;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public bool vulnerable = true, falling, ghost, ethereal;
    public bool CanBeGrabbed { get { return vulnerable && !falling && !ghost && !ethereal; } }
    public PlayerInputState m_inputState;
    public readonly HashSet<string> overrides = new HashSet<string>();
    public int writes, moves;
    public PlayerInputState CurrentInputState
    {
        get { return overrides.Count > 0 ? PlayerInputState.NoInput : m_inputState; }
        set { writes++; m_inputState = value; }
    }
    public void SetInputOverride(string key) { writes++; overrides.Add(key); }
    public void ClearInputOverride(string key) { writes++; overrides.Remove(key); }
    public IEnumerator Rope()
    {
        vulnerable = false;
        CurrentInputState = PlayerInputState.NoInput;
        yield return null;
        specRigidbody.center = new Vector2(12, 8);
        CurrentInputState = PlayerInputState.AllInput;
        vulnerable = true;
    }
    public RoomHandler GetPreviousRoom(RoomHandler origin) { return GameManager.Instance.Entrance; }
    public IEnumerator routine;
    public bool gun = true, hand = true, visible = true;
    public void ToggleGunRenderers(bool value, string reason) { gun = value; }
    public void ToggleHandRenderers(bool value, string reason) { hand = value; }
    public void ToggleRenderer(bool value, string reason) { visible = value; }
    public void StopCoroutine(IEnumerator target) { if (target == routine) routine = null; }
    public PlayerController knockbackDoer { get { return this; } }
    public float immunity;
    public void TriggerTemporaryKnockbackInvulnerability(float seconds) { immunity = seconds; }
    public void RespawnInPreviousRoom(bool heal, EscapeSealedRoomStyle style, bool reset, RoomHandler room)
    {
        if (heal || !reset) throw new Exception("unexpected respawn");
        routine = Respawn(room);
        EtgMultiplayerPlugin.GripMasterRespawnPostfix(this, style, ref routine);
        if (!routine.MoveNext()) throw new Exception("respawn did not start");
    }
    public static Action<PlayerController, PlayerInputState> CompileSetter(OpCode opcode)
    {
        var setter = AccessTools.PropertySetter(typeof(PlayerController), "CurrentInputState");
        var call = new CodeInstruction { opcode = opcode, operand = setter };
        var body = new DynamicMethod("RespawnSetter", typeof(void), new[] { typeof(PlayerController), typeof(PlayerInputState) });
        var generator = body.GetILGenerator();
        generator.Emit(OpCodes.Ldarg_0);
        generator.Emit(OpCodes.Ldarg_1);
        foreach (var operation in EtgMultiplayerPlugin.GripMasterRespawnTranspiler(new[] { call }))
        {
            if (operation.opcode != OpCodes.Call || !((MethodInfo)operation.operand).IsStatic)
                throw new Exception("unredirected respawn setter: " + opcode);
            generator.Emit(operation.opcode, (MethodInfo)operation.operand);
        }
        generator.Emit(OpCodes.Ret);
        return (Action<PlayerController, PlayerInputState>)body.CreateDelegate(typeof(Action<PlayerController, PlayerInputState>));
    }
    public static readonly Action<PlayerController, PlayerInputState> RespawnInput = CompileSetter(OpCodes.Call);
    public static readonly Action<PlayerController, PlayerInputState> OtherInput = CompileSetter(OpCodes.Callvirt);
    public readonly PlayerInputState[] rawDuringRespawn = new PlayerInputState[2];
    public PlayerController otherPlayer;
    private IEnumerator Respawn(RoomHandler room)
    {
        var game = GameManager.Instance;
        game.paused = game.PreventPausing = true;
        RespawnInput(this, PlayerInputState.NoInput);
        if (otherPlayer != null) OtherInput(otherPlayer, PlayerInputState.NoInput);
        rawDuringRespawn[0] = m_inputState;
        game.MainCameraController.SetManualControl(true, false);
        game.MainCameraController.OverridePosition = new Vector3 { x = 5 };
        gun = hand = visible = false;
        yield return null;
        CurrentRoom = room;
        moves++;
        gun = hand = visible = true;
        game.paused = game.PreventPausing = false;
        RespawnInput(this, PlayerInputState.AllInput);
        if (otherPlayer != null) OtherInput(otherPlayer, PlayerInputState.AllInput);
        rawDuringRespawn[1] = m_inputState;
    }
}
public class tk2dSpriteAnimator { public bool enabled = true; }
public class tk2dSpriteAnimationClip
{
    public string eventInfo = "hit";
    public tk2dSpriteAnimationClip GetFrame(int frame) { return this; }
}
public class GripMasterController
{
    public int Grip_OverrideRoomsToSendBackward, attacks;
    public void OnAttack() { attacks++; }
}
public class GripMasterBehavior
{
    public enum State { Grab, Miss }
    public State m_state;
    public bool m_sentPlayerBack;
    public int RoomsToSendBackward = 1, blanks;
    public string MissAnim = "miss";
    public void ForceBlank() { blanks++; }
    public IEnumerator ForceAnimateCR(PlayerController player) { while (!m_sentPlayerBack) yield return null; }
}
public class AIActor
{
    public SpeculativeRigidbody TargetRigidbody = new SpeculativeRigidbody();
    public RoomHandler ParentRoom;
    public AIActor ShadowObject;
    public AIActor sprite, aiAnimator;
    public float HeightOffGround, safeDistance;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public GripMasterController controller = new GripMasterController();
    public AIActor() { sprite = aiAnimator = this; }
    public T GetComponent<T>() where T : class { return controller as T ?? spriteAnimator as T; }
    public void MoveToSafeSpot(float distance) { safeDistance = distance; }
    public string playing;
    public void PlayUntilFinished(string clip) { playing = clip; }
}
public static class BraveUtility
{
    public static T RandomElement<T>(List<T> entries) { return entries[0]; }
}
namespace EtgMultiplayer
{
    static class WireProtocol { public const uint Magic = 0x4D475445; }
    public partial class EtgMultiplayerPlugin
    {
        class EnemyState { internal AIActor actor; }
        class PeerHandle { }
        class Peer { internal PeerHandle handle = new PeerHandle(); internal RoomHandler room; }
        internal static EtgMultiplayerPlugin Instance;
        internal const int MaxPeers = 3;
        internal bool EscapeWorldIsCoopDown(int slot) { throw new NotSupportedException(); }
        internal bool EscapeWorldTryCoopPosition(int slot, out Vector2 position) { throw new NotSupportedException(); }
        bool EscapeRoomOccupied(RoomHandler room, bool dependencies) { return false; }
        bool IsLivingLocalRoomOccupant(PlayerController player) { return true; }
        RoomHandler ResolveRemoteRoom(Peer peer) { return peer.room; }
        const float PeerTimeout = 5f;
        const byte ProtocolRevision = 255, mySlot = 2;
        bool hosting, IsClient, sessionStarted = true;
        readonly PeerHandle manualPeer = new PeerHandle();
        readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        readonly Queue<byte[]> outbound = new Queue<byte[]>();
        EtgMultiplayerPlugin networkRoomLedger { get { return this; } }
        bool applying;
        bool BeginApply() { bool previous = applying; applying = true; return previous; }
        void RestoreApply(bool value) { applying = value; }
        void LogBoth(string error) { throw new Exception(error); }
        void SendWorldPacket(byte[] packet, PeerHandle recipient)
        {
            Require(recipient == (IsClient ? manualPeer : remotePlayers[mySlot].handle), "recipient");
            outbound.Enqueue(packet);
        }
        static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
        public static int Main()
        {
            int failed = 0;
            foreach (string scenario in new[] {
                "rope-first", "reject-first", "reject-cancel", "reject-clear", "close", "cancel", "timeout", "clear",
                "other-writer", "raw-lock", "commit", "commit-cancel", "commit-clear", "commit-writer", "commit-close",
                "commit-camera", "commit-reentry", "commit-manual", "commit-occupied", "commit-replay" })
            {
                try { Run(scenario); Console.WriteLine("PASS " + scenario); }
                catch (Exception error) { failed++; Console.WriteLine("FAIL " + scenario + ": " + error.Message); }
            }
            return failed;
        }
        static GripMasterBanishEvent Receive(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin receiver, GripMasterBanishKind kind)
        {
            GripMasterBanishEvent message;
            Require(GripMasterBanishWire.TryRead(sender.outbound.Dequeue(), ProtocolRevision, out message) && message.Kind == kind, "expected " + kind);
            Instance = receiver;
            receiver.HandleGripMasterBanish(message, sender.IsClient ? mySlot : 0);
            return message;
        }
        static void Run(string scenario)
        {
            Time.unscaledTime = 0;
            var host = new EtgMultiplayerPlugin { hosting = true };
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var game = GameManager.Instance = new GameManager();
            var origin = new RoomHandler { distanceFromEntrance = 1, basePosition = new IntVector2 { x = 3 } };
            var destination = game.Entrance = new RoomHandler();
            origin.connectedRooms.Add(destination);
            game.rooms.AddRange(new[] { origin, destination });
            var firstShot = new Projectile(origin);
            var secondShot = new Projectile(origin);
            var arrival = new Projectile(destination);
            var unrelated = new Projectile(new RoomHandler());
            StaticReferenceManager.AllProjectiles = Array.AsReadOnly(new[] { firstShot, arrival, secondShot, unrelated });
            if (scenario == "commit-occupied") host.remotePlayers.Add(1, new Peer { room = origin });
            var player = game.PrimaryPlayer;
            player.CurrentRoom = origin;
            PlayerController.OtherInput(player, PlayerInputState.NoMovement);
            Require(player.CurrentInputState == PlayerInputState.NoMovement && player.writes == 1, "unowned native callvirt setter");
            player.CurrentInputState = PlayerInputState.AllInput;
            var actor = new AIActor { ParentRoom = origin };
            var behavior = new GripMasterBehavior();
            var peer = new Peer();
            host.remotePlayers.Add(mySlot, peer);
            host.peers.Add(peer.handle, peer);
            host.remoteTargetBodies.Add(mySlot, actor.TargetRigidbody);
            host.enemyStates.Add(11, new EnemyState { actor = actor });
            Instance = host;
            bool hit = false;
            host.gripMasterBanishTailState.nextGripMasterBanish = 8;
            Require(!GripMasterHitPrefix(behavior, new tk2dSpriteAnimationClip(), 0, actor, actor.controller, Vector2.zero,
                ref hit, ref behavior.m_state) && hit && !actor.spriteAnimator.enabled, "host grab");
            var rope = player.Rope();
            bool rejected = scenario.StartsWith("reject") || scenario == "rope-first";
            if (scenario == "rope-first") Require(rope.MoveNext() && !player.CanBeGrabbed, "rope lock");
            else if (rejected) player.specRigidbody.center = new Vector2(1.01f, 0);
            else
            {
                player.CurrentInputState = PlayerInputState.NoMovement;
                player.SetInputOverride("menu");
            }
            int before = player.writes;
            var offer = Receive(host, client, GripMasterBanishKind.Offer);
            Require(player.writes == before + (rejected ? 0 : 1), "offer writes");
            var reply = rejected ? GripMasterBanishKind.Rejected : GripMasterBanishKind.Accepted;
            Receive(client, host, reply);
            Instance = client;
            if (rejected)
            {
                Require(behavior.m_state == GripMasterBehavior.State.Miss && actor.spriteAnimator.enabled, "miss recovery");
                if (scenario == "rope-first") Require(!rope.MoveNext() && player.vulnerable, "rope unlock");
                else Require(rope.MoveNext(), "external lock");
                before = player.writes;
                var state = player.CurrentInputState;
                client.HandleGripMasterBanish(new GripMasterBanishEvent(GripMasterBanishKind.Closed, mySlot, 8, 11, 0, 0, 0, 0), 0);
                Require(player.writes == before, "stale attempt");
                if (scenario == "reject-clear") client.ClearGripMasterBanish();
                else if (scenario == "reject-cancel") client.HandleGripMasterBanish(offer.WithKind(GripMasterBanishKind.Cancel), 0);
                else Receive(host, client, GripMasterBanishKind.Closed);
                Require(player.writes == before && player.CurrentInputState == state, "unowned write: " + state + " -> " + player.CurrentInputState);
            }
            else
            {
                player.ClearInputOverride("menu");
                Require(player.CurrentInputState == PlayerInputState.NoInput, "accepted but not locked");
                before = player.writes;
                client.HandleGripMasterBanish(new GripMasterBanishEvent(GripMasterBanishKind.Closed, 1, 9, 11, 0, 0, 0, 0), 0);
                client.HandleGripMasterBanish(offer.WithKind(GripMasterBanishKind.Cancel), 1);
                Require(before == player.writes, "wrong slot or sender");
                if (scenario.StartsWith("commit"))
                {
                    var camera = game.MainCameraController;
                    if (scenario == "commit-manual") player.otherPlayer = new PlayerController();
                    camera.ManualControl = scenario == "commit-manual";
                    camera.OverridePosition = new Vector3 { x = 11 };
                    Instance = host;
                    host.TickGripMasterBanish();
                    Require(firstShot.deaths == 0 && secondShot.deaths == 0, "cleared on Commit before transfer");
                    var commit = Receive(host, client, GripMasterBanishKind.Commit);
                    client.HandleGripMasterBanish(commit, 0);
                    Require(game.paused && !player.visible && player.routine != null && player.immunity == 1, "commit start");
                    Require(player.rawDuringRespawn[0] == PlayerInputState.NoMovement && player.writes == before, "owned setter wrote raw NoInput");
                    if (player.otherPlayer != null) Require(player.otherPlayer.writes == 1 && player.otherPlayer.CurrentInputState == PlayerInputState.NoInput, "unowned player lock suppressed");
                    if (scenario == "commit-reentry")
                    {
                        IEnumerator second = player.Rope();
                        var native = second;
                        GripMasterRespawnPostfix(player, PlayerController.EscapeSealedRoomStyle.GRIP_MASTER, ref second);
                        Require(second == native, "second native coroutine was hijacked");
                    }
                    if (scenario == "commit-close" || scenario == "commit-cancel" || scenario == "commit-clear" || scenario == "commit-camera")
                    {
                        var stale = player.routine;
                        if (scenario == "commit-camera") camera.OverridePosition = new Vector3 { x = 29 };
                        if (scenario == "commit-clear") client.ClearGripMasterBanish();
                        else if (scenario == "commit-cancel")
                        {
                            Instance = host;
                            Time.unscaledTime = 13f;
                            host.TickGripMasterBanish();
                            Receive(host, client, GripMasterBanishKind.Cancel);
                        }
                        else client.HandleGripMasterBanish(offer.WithKind(scenario == "commit-close" ? GripMasterBanishKind.Closed : GripMasterBanishKind.Cancel), 0);
                        Require(player.routine == null && player.moves == 0 && player.writes == before + 1 && player.CurrentInputState == PlayerInputState.NoMovement, "did not retire running grab once");
                        Require(!game.paused && camera.ManualControl == (scenario == "commit-camera"), "camera ownership lost on cancellation");
                        camera.SetManualControl(true, false);
                        camera.OverridePosition = new Vector3 { x = 30 };
                        int cameraWrites = camera.writes;
                        var next = new GripMasterBanishEvent(GripMasterBanishKind.Offer, mySlot, 10, 11, offer.Origin, offer.Origin, 0, 0);
                        client.HandleGripMasterBanish(next, 0);
                        GripMasterBanishEvent accepted;
                        Require(GripMasterBanishWire.TryRead(client.outbound.Dequeue(), ProtocolRevision, out accepted)
                            && accepted.Kind == GripMasterBanishKind.Accepted, "new lock not acquired");
                        int lockedWrites = player.writes;
                        client.HandleGripMasterBanish(offer.WithKind(GripMasterBanishKind.Cancel), 0);
                        Require(!stale.MoveNext() && player.moves == 0 && player.CurrentRoom == origin && origin.IsSealed
                            && player.writes == lockedWrites && player.CurrentInputState == PlayerInputState.NoInput
                            && camera.ManualControl && camera.OverridePosition.x == 30 && camera.writes == cameraWrites
                            && client.outbound.Count == 0, "retired MoveNext altered next owner");
                        client.HandleGripMasterBanish(next.WithKind(GripMasterBanishKind.Closed), 0);
                        Require(camera.writes == cameraWrites && player.visible && player.hand && player.gun, "old cleanup affected next camera");
                    }
                    else
                    {
                        if (scenario == "commit-writer") player.CurrentInputState = PlayerInputState.NoInput;
                        Require(!player.routine.MoveNext() && player.moves == 1 && player.CurrentRoom == destination && !origin.IsSealed, "transfer");
                        Require(player.rawDuringRespawn[1] == (scenario == "commit-writer" ? PlayerInputState.NoInput : PlayerInputState.NoMovement), "owned setter wrote raw AllInput");
                        if (player.otherPlayer != null) Require(player.otherPlayer.writes == 2 && player.otherPlayer.CurrentInputState == PlayerInputState.AllInput, "unowned player unlock suppressed");
                        Require(camera.ManualControl == (scenario == "commit-manual") && (!camera.ManualControl || camera.OverridePosition.x == 11), "initial camera not restored");
                        Require(EscapeWorldProjectiles(origin, PlayerController.EscapeSealedRoomStyle.GRIP_MASTER).Count == 0,
                            "client selected authoritative projectiles");
                        var applied = Receive(client, host, GripMasterBanishKind.Applied);
                        Require(behavior.m_sentPlayerBack, "missing Applied");
                        host.TickGripMasterBanish();
                        if (scenario == "commit-replay")
                        {
                            host.HandleGripMasterBanish(applied, mySlot);
                            host.TickGripMasterBanish();
                        }
                        Receive(host, client, GripMasterBanishKind.Closed);
                    }
                    Require(!game.paused && player.visible && player.hand && player.gun, "respawn cleanup");
                }
                else if (scenario == "clear") client.ClearGripMasterBanish();
                else if (scenario == "timeout") { Time.unscaledTime = 6.1f; client.TickGripMasterBanish(); }
                else
                {
                    if (scenario == "other-writer") player.CurrentInputState = PlayerInputState.AllInput;
                    if (scenario == "raw-lock") player.CurrentInputState = PlayerInputState.NoInput;
                    player.SetInputOverride("pause");
                    client.HandleGripMasterBanish(offer.WithKind(scenario == "close" ? GripMasterBanishKind.Closed : GripMasterBanishKind.Cancel), 0);
                    Require(player.CurrentInputState == PlayerInputState.NoInput, "external override lost");
                    player.ClearInputOverride("pause");
                }
                var expected = scenario == "other-writer" ? PlayerInputState.AllInput :
                    scenario == "raw-lock" || scenario == "commit-writer" ? PlayerInputState.NoInput : PlayerInputState.NoMovement;
                Require(player.CurrentInputState == expected && player.overrides.Count == 0, "lost input owner: expected " + expected + ", got " + player.CurrentInputState);
            }
            int expectedDeaths = behavior.m_sentPlayerBack && scenario != "commit-occupied" ? 1 : 0;
            Require(firstShot.deaths == expectedDeaths && secondShot.deaths == expectedDeaths,
                "origin projectile deaths: expected " + expectedDeaths + " each, got " + firstShot.deaths + "," + secondShot.deaths);
            Require(arrival.deaths == 0 && unrelated.deaths == 0, "cleared outside the origin");
            before = player.writes;
            client.HandleGripMasterBanish(offer.WithKind(GripMasterBanishKind.Closed), 0);
            client.HandleGripMasterBanish(offer.WithKind(GripMasterBanishKind.Closed), 0);
            client.HandleGripMasterBanish(offer.WithKind(GripMasterBanishKind.Cancel), 0);
            if (scenario == "commit" || scenario == "commit-cancel")
            {
                int replies = client.outbound.Count;
                player.RespawnInPreviousRoom(false, PlayerController.EscapeSealedRoomStyle.GRIP_MASTER, true, origin);
                Require(player.CurrentInputState == PlayerInputState.NoInput && !player.routine.MoveNext()
                    && player.CurrentInputState == PlayerInputState.AllInput && player.writes == before + 2
                    && client.outbound.Count == replies, "finished attempt took over unrelated native respawn");
                before = player.writes;
            }
            client.ClearGripMasterBanish();
            Require(player.writes == before, "terminal replay wrote input");
        }
    }
}
