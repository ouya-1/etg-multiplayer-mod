using System;
using System.Collections.Generic;
using UnityEngine;
using InControl;

namespace InControl
{
    public enum InputControlType { Action1 }
    public enum Key { E }
    public interface IInputControl {}
    public class InputControl : OneAxisInputControl { public static readonly InputControl Null = new InputControl(); }
    static class Utility
    {
        public static float Abs(float value) => Math.Abs(value);
        public static bool Approximately(float left, float right) => left == right;
        public static bool IsNotZero(float value) => value != 0;
        public static bool AbsoluteIsOverThreshold(float value, float threshold) => Abs(value) > threshold;
        public static float ApplyDeadZone(float value, float low, float high) => throw new NotSupportedException();
        public static float ValueFromSides(float negative, float positive) => throw new NotSupportedException();
    }
}

public class InteractButton : OneAxisInputControl
{
    readonly HashSet<object> bindings = new HashSet<object>();
    ulong tick;
    public void AddDefaultBinding(object binding) => bindings.Add(binding);
    public void Sample(object key) => CommitWithState(bindings.Contains(key), ++tick, BraveTime.DeltaTime);
}

public partial class GungeonActions
{
    public readonly InteractButton InteractAction = new InteractButton();
    public readonly Stick Move = new Stick();
    public class Stick { public Vector2 Vector; }
}

public class BraveInput
{
    public static BraveInput Local;
    public static BraveInput GetInstanceForPlayer(int index) => Local;
    public GungeonActions ActiveActions = new GungeonActions();
}

public class Minimap { public static bool HasInstance => true; public static Minimap Instance = new Minimap(); public bool IsFullscreen; }
public static class BraveTime { public const float DeltaTime = 0.02f; }
public static class BraveUtility { public static Vector2 GetMajorAxis(Vector2 direction) => new Vector2(1, 0); }
public static class AkSoundEngine { public static void PostEvent(string name, object target) {} }

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude => x * x + y * y;
        public static float Dot(Vector2 left, Vector2 right) => left.x * right.x + left.y * right.y;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public static Vector2 operator +(Vector2 left, Vector2 right) => new Vector2(left.x + right.x, left.y + right.y);
        public static Vector2 operator -(Vector2 left, Vector2 right) => new Vector2(left.x - right.x, left.y - right.y);
        public static Vector2 Lerp(Vector2 start, Vector2 end, float fraction) =>
            new Vector2(start.x + (end.x - start.x) * fraction, start.y + (end.y - start.y) * fraction);
        public RoomHandler GetAbsoluteRoom() => RoomHandler.Room;
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public Vector2 XY() => this;
        public static implicit operator Vector2(Vector3 point) => new Vector2(point.x, point.y);
        public static implicit operator Vector3(Vector2 point) => new Vector3(point.x, point.y, 0f);
        public RoomHandler GetAbsoluteRoom() => RoomHandler.Room;
    }

    public class Transform { public Vector3 position; }

    public static class Time
    {
        public static int frameCount = 37;
        public static float unscaledTime;
        public static float realtimeSinceStartup => unscaledTime;
    }

    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Exp(float value) => (float)Math.Exp(value);
        public static float Sign(float value) => value < 0 ? -1 : 1;
        public static float Clamp01(float value) => Math.Clamp(value, 0f, 1f);
        public static float Max(float first, float second) => Math.Max(first, second);
        public static float Min(float first, float second) => Math.Min(first, second);
        public static float MoveTowards(float start, float end, float step) => start + Math.Clamp(end - start, -step, step);
    }
}

public class RoomHandler
{
    public static readonly RoomHandler Room = new RoomHandler();
    public RoomHandler area => this;
    public Vector2 basePosition;
}

public class SerializedPath {}
public class PathMover {
    public float PathSpeed; public bool Paused; public int CurrentIndex;
    public float AbsPathSpeed => Math.Abs(PathSpeed);
    public Vector2 GetPositionOfNode(int index) => new Vector2(20f, 5f);
}
public class SpeculativeRigidbody
{
    public readonly Transform transform = new Transform();
    public Vector2 UnitCenter => transform.position;
    public Vector2 UnitBottomCenter => transform.position;
    public Vector2 Velocity;
    public int reinitializations, temporary;
    public readonly HashSet<SpeculativeRigidbody> exceptions = new HashSet<SpeculativeRigidbody>();
    public void RegisterSpecificCollisionException(SpeculativeRigidbody other) => exceptions.Add(other);
    public void DeregisterSpecificCollisionException(SpeculativeRigidbody other) => exceptions.Remove(other);
    public void RegisterTemporaryCollisionException(SpeculativeRigidbody other, float seconds, object filter) { temporary++; }
    public void Reinitialize() { reinitializations++; }
}

public enum PlayerInputState { AllInput, NoMovement, NoInput, FoyerInputOnly }
public class HealthHaver { public bool IsAlive = true; }
public class KnockbackDoer { public float weight = 2f; }
public class GameActor {}
public partial class PlayerController : GameActor
{
    public int PlayerIDX;
    public bool WasPausedThisFrame;
    public bool IsGhost, FallingProhibited, ZeroVelocityThisFrame;
    public PlayerInputState CurrentInputState;
    public MineCartController currentMineCart;
    public HealthHaver healthHaver = new HealthHaver();
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Transform transform => specRigidbody.transform;
    public Vector2 CenterPosition => transform.position;
}

public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance => Instance != null;
    public bool IsPaused;
    public PlayerController PrimaryPlayer = new PlayerController();
}

public class tk2dBaseSprite
{
    public float HeightOffGround;
    public bool IsPerpendicular;
    public int depthUpdates;
    public void UpdateZDepth() { depthUpdates++; }
}

public class tk2dSpriteAnimator
{
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
}

public class CartBody {
    public Transform transform => ((MineCartController)this).specRigidbody.transform;
    public object gameObject => this;
}
public partial class MineCartController
{
    public readonly PathMover mover = new PathMover();
    public GameActor m_rider, m_secondaryRider;
    public GameActor CurrentInhabitant => m_rider;
    public float MaxSpeed = 10f, m_justRolledInTimer, m_lastAccelVector;
    public float MaxSpeedPlayer => MaxSpeed;
    void Evacuate() { evacuations++; }
    void EvacuateSecondary() { evacuations++; }
    public enum CartOccupationState { EMPTY, PLAYER, ENEMY, CARGO }
    public CartOccupationState occupation = CartOccupationState.EMPTY;
    public int identityReads;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public tk2dSpriteAnimator childAnimator = new tk2dSpriteAnimator();
    public int GetInstanceID() { identityReads++; return 42; }
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public int boards, evacuations;
    public void BecomeOccupied(PlayerController player) { boards++; player.currentMineCart = this; }
    public void EvacuateSpecificPlayer(PlayerController player, bool pit) { evacuations++; player.currentMineCart = null; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted;
        private int wheelCalls;
        private static int checks, failures;

        private const int MaxPeers = 3;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255, MsgMineCartRequest = 0x8C, MsgMineCartState = 0x8D;
        private byte mySlot;
        private bool IsClient => mySlot != 0;
        private bool hosting => !IsClient;
        private bool HasManualPeer => IsClient;
        private bool settlementPending, settlementFinalized, localDowned;
        private bool personalPauseActive;
        private PlayerController personalPausePlayer;
        private BraveInput input = new BraveInput();
        private static bool TryGetBraveInput(PlayerController local, out BraveInput result) {
            result = BraveInput.GetInstanceForPlayer(local.PlayerIDX); return true;
        }
        private struct PeerHandle {}
        private PeerHandle manualPeer;
        private class Peer
        {
            public int assignedSlot;
            public bool hasPos = true, down;
            public float lastPacketTime;
            public Vector2 netPos;
        }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private bool IsCoopDown(int slot) => slot == 0 ? localDowned : remotePlayers[slot].down;
        private readonly List<byte[]> sent = new List<byte[]>();
        private void SendWorldPacket(byte[] packet, PeerHandle target) => sent.Add(packet);
        private void BroadcastWorldPacket(byte[] packet) => sent.Add(packet);
        private void MineCartLog(string channel, string message) {}
        private void LogBoth(string message) {}
        private void TickMineCartSeats() {}
        private void LogCartAppearance() {}
        private void OnTeleportedObstacleReinitialized(SpeculativeRigidbody body) {}
        private void StaticWarpCartToStart(PathMover mover, MineCartController cart) => throw new NotSupportedException();
        private MineCartHandle FindMineCartHandle(int key, Vector2 pose) => mineCartHandles[key];

        private int MineCartKey(MineCartController cart) { return 7; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        private void RestateCartWheelAnimation(MineCartController cart, int key, Vector2 step, bool vertical)
        {
            wheelCalls++;
        }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static void CheckDiagnostics(EtgMultiplayerPlugin plugin, MineCartController cart, string reason)
        {
            Check(cart.identityReads == 1, reason + "/identity-read-once");
            Check(plugin.cartRestateCalls.Count == 1 && plugin.cartRestateCalls[42] == 1,
                reason + "/actual-call-dictionary");
            Check(plugin.cartRestateLastFrame.Count == 1 && plugin.cartRestateLastFrame[42] == Time.frameCount,
                reason + "/actual-frame-dictionary");
            Check(plugin.cartRestateBails.Count == 1 && plugin.cartRestateBails[42].Count == 1
                && plugin.cartRestateBails[42].ContainsKey(reason) && plugin.cartRestateBails[42][reason] == 1,
                reason + "/actual-bail-histogram");
        }

        private readonly GameManager game = new GameManager();
        private PlayerController player => game.PrimaryPlayer;
        private MineCartController vehicle => mineCartHandles[7].cart;

        private void Select()
        {
            Instance = this;
            GameManager.Instance = game;
            BraveInput.Local = input;
        }

        private static EtgMultiplayerPlugin Endpoint(byte slot)
        {
            Time.unscaledTime = 0f;
            var plugin = new EtgMultiplayerPlugin { sessionStarted = true, mySlot = slot };
            plugin.Select();
            plugin.player.transform.position = new Vector2(10f, 5f);
            for (int key = 7; key <= 8; key++)
            {
                var cart = new MineCartController();
                cart.transform.position = plugin.player.transform.position;
                plugin.mineCartHandles[key] = new MineCartHandle { key = key, cart = cart, seat = cart.transform, mover = new PathMover() };
            }
            for (int peer = 1; peer <= MaxPeers; peer++)
                plugin.remotePlayers[peer] = new Peer { assignedSlot = peer, netPos = plugin.player.CenterPosition };
            return plugin;
        }

        private void Tick(float time)
        {
            Select();
            Time.unscaledTime = time;
            TickMineCart(0.125f);
        }

        private void Board(int slot, int key = 7)
        {
            Select();
            ApplyCartBoard(slot, key, mineCartHandles[key].cart.transform.position, player.CenterPosition);
        }

        private void Deliver(EtgMultiplayerPlugin target)
        {
            target.Select();
            foreach (byte[] packet in sent)
            {
                if (packet[4] == 0x8D && target.IsClient) target.HandleMineCartState(packet);
                else if (packet[4] == 0x8C && !target.IsClient) target.HandleMineCartRequest(packet, target.remotePlayers[mySlot]);
                else throw new InvalidOperationException("unexpected cart message");
            }
            sent.Clear();
        }

        private static void Heartbeat(bool ghost)
        {
            var host = Endpoint(0);
            var driver = Endpoint(1);
            host.Board(1);
            host.Board(2);
            host.Deliver(driver);
            driver.Tick(0f);
            host.player.IsGhost = host.localDowned = ghost;
            int heartbeats = 0;
            for (int step = 1; step <= 24; step++)
            {
                float time = step * 0.125f;
                driver.vehicle.transform.position = new Vector2(10f + step * 0.25f, 5f);
                driver.Tick(time);
                driver.Deliver(host);
                foreach (Peer peer in host.remotePlayers.Values)
                {
                    peer.lastPacketTime = time;
                    peer.netPos = driver.vehicle.transform.position;
                }
                host.Tick(time);
                heartbeats += host.sent.FindAll(packet => packet[20] == 2 && packet[21] == 1).Count;
                host.Deliver(driver);
            }
            bool atLimit = driver.LocalCartKey() == 7;
            driver.Tick(3.01f);
            string label = ghost ? "heartbeat/ghost" : "heartbeat/normal";
            Console.WriteLine(label + " reports=" + host.mineCartState.cartPoseReports + " states=" + heartbeats
                + " key@3.00=" + (atLimit ? 7 : 0) + " key@3.01=" + driver.LocalCartKey());
            Check(host.mineCartState.cartPoseReports == 24 && heartbeats == 24, label + "/remote-driver-and-live-passenger");
            Check(atLimit && driver.LocalCartKey() == 7 && driver.vehicle.evacuations == 0
                && host.vehicle.transform.position.x > 15.9f, label + "/moving-mirror-and-driver-still-aboard");
        }

        private static void HeartbeatControls()
        {
            var host = Endpoint(0);
            var driver = Endpoint(1);
            host.Board(1);
            byte[] replay = host.sent[0];
            host.Deliver(driver);
            driver.Tick(0f);
            driver.Tick(2.9f);
            driver.Deliver(host);
            driver.HandleMineCartState(replay);
            driver.Tick(3f);
            Check(driver.LocalCartKey() == 7 && driver.vehicle.evacuations == 0, "outage/exactly-three");
            driver.Tick(3.01f);
            Check(driver.LocalCartKey() == 0 && driver.vehicle.evacuations == 1 && driver.mineCartState.cartStaleTables == 1,
                "outage/uplink-and-replay-do-not-refresh");
            host.player.IsGhost = host.localDowned = true;
            host.Tick(3f);
            Check(host.HasCartRiders(7), "outage/host-peer-at-three");
            host.Tick(3.01f);
            Check(!host.HasCartRiders(7) && host.mineCartState.cartEvictions == 1, "outage/host-evicts-silent-peer");

            host = Endpoint(0);
            host.Board(1);
            host.Board(0);
            host.Tick(0f);
            host.sent.Clear();
            host.player.IsGhost = host.localDowned = true;
            host.Tick(0.2f);
            Check(host.LocalCartKey() == 0 && host.mineCartState.cartPinsReleased == 1 && host.sent.Count == 1
                && host.sent[0][20] == 1 && host.sent[0][21] == 1, "heartbeat/host-passenger-down-releases-once");
            host.player.IsGhost = host.localDowned = false;
            host.Tick(0.4f);
            Check(host.sent.Count == 2 && host.LocalCartKey() == 0 && host.cartDrivers[7] == 1, "heartbeat/short-down-and-revive");
            host.Board(2);
            host.remotePlayers[2].down = true;
            host.Tick(0.6f);
            Check(host.cartRiders[7].Count == 1 && host.cartDrivers[7] == 1, "heartbeat/remote-passenger-only-down");
            host.sent.Clear();
            host.player.IsGhost = host.localDowned = true;
            host.settlementPending = true;
            host.Tick(1f);
            host.settlementPending = false;
            host.settlementFinalized = true;
            host.Tick(2f);
            host.player.IsGhost = host.localDowned = false;
            host.Tick(3f);
            Check(host.sent.Count == 0, "heartbeat/settlement-stops-authority");
        }

        private static bool Parked(byte[] packet) => packet[4] == 0x8D && BitConverter.ToInt32(packet, 8) == 7
            && packet[20] == 0 && packet[21] == 255 && packet[26] == 1;

        private static void EmptyBursts(string scenario)
        {
            var host = Endpoint(0);
            var driver = Endpoint(1);
            host.Board(1);
            if (scenario == "two") host.Board(2, 8);
            host.Deliver(driver);
            driver.Tick(0f);
            driver.vehicle.EvacuateSpecificPlayer(driver.player, false);
            driver.Tick(0f);
            byte[] leave = driver.sent[0];
            driver.Deliver(host);
            host.HandleMineCartRequest(leave, host.remotePlayers[1]);
            byte[] first = host.sent[0];
            uint seq = BitConverter.ToUInt32(first, 28);
            Check(host.sent.Count == 1 && Parked(first) && seq != 0 && !host.HasCartRiders(7), scenario + "/leave-and-repeat");
            host.sent.Clear();
            driver.Tick(0.14f);
            Check(driver.LocalCartKey() == 7 && driver.player.currentMineCart == null, scenario + "/first-lost-before-retry");
            host.Tick(0.14f);
            Check(!host.sent.Exists(Parked), scenario + "/no-early-burst");
            host.Tick(0.16f);
            int atFirstRetry = host.sent.FindAll(Parked).Count;
            if (scenario == "late") host.Board(2, 8);
            host.Tick(0.37f);
            host.Tick(1f);
            var retries = host.sent.FindAll(Parked);
            Console.WriteLine("parked/" + scenario + " sends=" + (1 + retries.Count) + " retries@.16=" + atFirstRetry);
            Check(atFirstRetry == 1 && retries.Count == 2 && retries.TrueForAll(packet =>
                BitConverter.ToUInt32(packet, 28) == seq && BitConverter.ToSingle(packet, 12) == 10f
                && BitConverter.ToSingle(packet, 16) == 5f), scenario + "/two-same-seq-pose-bursts");
            host.Deliver(driver);
            driver.Tick(1.49f);
            driver.Tick(1.51f);
            Check(driver.LocalCartKey() == 0 && driver.vehicle.boards == 1 && driver.mineCartState.pendingCartRequest == null
                && driver.mineCartHandles[7].mover.Paused, scenario + "/no-old-driver-after-leave-grace");
            int applied = driver.vehicle.specRigidbody.reinitializations;
            host.ReplayMineCartBaselineTo(new PeerHandle());
            Check(host.sent.Exists(packet => Parked(packet) && BitConverter.ToUInt32(packet, 28) == seq), scenario + "/replay-available");
            host.Deliver(driver);
            driver.Tick(2f);
            Check(applied == 1 && driver.vehicle.specRigidbody.reinitializations == applied,
                scenario + "/duplicate-and-baseline-only-applied-once");
        }

        private static void Reboard()
        {
            var host = Endpoint(0);
            var driver = Endpoint(1);
            host.Board(1);
            host.ApplyCartLeave(1, 7);
            byte[] delayed = host.sent[1];
            host.sent.Clear();
            host.Board(1);
            host.Tick(0.16f);
            host.Tick(0.37f);
            host.ReplayMineCartBaselineTo(new PeerHandle());
            Check(host.sent.Count == 4 && !host.sent.Exists(Parked), "reboard/cancel-bursts-and-replay-occupied-only");
            host.Deliver(driver);
            driver.HandleMineCartState(delayed);
            driver.Tick(1.6f);
            Check(driver.LocalCartKey() == 7 && driver.player.currentMineCart == driver.vehicle
                && !driver.mineCartHandles[7].mover.Paused, "reboard/old-empty-cannot-undo-new-board");
        }

        private static void SwapBeforeOldCartUpdate()
        {
            var host = Endpoint(0);
            var client = Endpoint(1);
            host.Board(1);
            host.Board(2);
            host.Deliver(client);
            client.Tick(0f);
            client.vehicle.EvacuateSpecificPlayer(client.player, false);
            client.Tick(.02f);
            var next = client.mineCartHandles[8].cart;
            client.SendOrApplyCartBoard(next, 8, client.player);
            host.SendCartState(7, true);
            client.Deliver(host);
            Check(host.sent.Count == 3 && host.cartDrivers[7] == 2 && host.cartDrivers[8] == 1,
                "swap/old-heartbeat-transfer-and-new-board");

            // Deliver the new board before both the old heartbeat and the driver transfer.
            client.Select();
            client.HandleMineCartState(host.sent[2]);
            client.Tick(.05f);
            Check(client.LocalCartKey() == 8 && client.player.currentMineCart == next,
                "swap/new-seat-before-old-transfer");
            client.HandleMineCartState(host.sent[0]);
            client.Tick(.1f);
            Check(client.player.currentMineCart == next && client.cartDrivers[7] == 2
                && client.cartRiders[7].Count == 1 && client.cartRiders[7][0] == 2,
                "swap/delayed-heartbeat-keeps-other-rider-only");
            client.HandleMineCartState(host.sent[1]);
            client.Tick(.15f);
            Check(client.player.currentMineCart == next && next.boards == 1 && client.vehicle.boards == 1,
                "swap/no-reboarding-old-driver");

            host.sent.Clear();
            host.Board(1, 7);
            host.Deliver(client);
            client.Tick(.2f);
            Check(client.LocalCartKey() == 7 && client.cartDrivers[7] == 2 && client.player.FallingProhibited,
                "swap/return-as-passenger");
        }

        private static void Passenger(byte slot, object key)
        {
            var host = Endpoint(0);
            var passenger = slot == 0 ? host : Endpoint(slot);
            int driver = slot == 0 ? 1 : 0;
            host.Board(driver);
            host.Board(slot);
            if (slot != 0) host.Deliver(passenger);
            var action = passenger.input.ActiveActions.InteractAction;
            action.Sample(key);
            passenger.Tick(0f);
            action.Sample(key);
            passenger.Tick(.05f);
            var body = passenger.player.specRigidbody;
            var car = passenger.vehicle.specRigidbody;
            Check(passenger.player.FallingProhibited && body.exceptions.Contains(car) && car.exceptions.Contains(body)
                && passenger.player.currentMineCart == null, "board and hold never leaves");
            foreach (string block in new[] { "menu", "map", "pause", "override", "resume", "none" }) {
                passenger.personalPauseActive = block == "menu";
                passenger.game.IsPaused = block == "pause";
                Minimap.Instance.IsFullscreen = block == "map";
                passenger.player.WasPausedThisFrame = block == "resume";
                passenger.player.CurrentInputState = block == "override" ? PlayerInputState.NoInput : PlayerInputState.NoMovement;
                action.Sample(null);
                action.Sample(key);
                Check(action.WasPressed && !passenger.player.CanInteract(passenger.vehicle), block + "/native interaction unavailable");
                passenger.Tick(.1f);
                if (block != "none") Check(passenger.mineCartState.cartLeaveRequests == 0 && action.WasPressed, block + "/no leave");
            }
            Check(!passenger.player.CanInteract(passenger.vehicle), "leave consumed before generic interaction");
            action.Sample(key);
            passenger.Tick(.13f);
            if (slot != 0) {
                Check(passenger.sent.Count == 1 && passenger.sent[0][4] == 0x8C, "single client leave");
                passenger.Deliver(host);
                host.Deliver(passenger);
            }
            passenger.Tick(.15f);
            Check(passenger.mineCartState.cartLeaveRequests == 1 && passenger.mineCartState.cartPinsReleased == 1
                && passenger.mineCartState.cartPins == 1 && passenger.LocalCartKey() == 0 && host.cartDrivers[7] == driver
                && host.cartRiders[7].Count == 1, key + "/passenger alone left");
            Check(!passenger.player.FallingProhibited && passenger.player.CurrentInputState == PlayerInputState.AllInput
                && !body.exceptions.Contains(car) && !car.exceptions.Contains(body) && body.temporary == 1 && car.temporary == 1,
                key + "/release restores movement and collision");
        }

        private static void DriverMenu(object key, float speed, bool menu, bool move, bool pause = false)
        {
            var host = Endpoint(0);
            host.Board(1);
            host.Board(0);
            host.Tick(0f);
            host.ApplyCartLeave(1, 7);
            host.Tick(.1f);
            var cart = host.vehicle;
            cart.m_rider = host.player;
            cart.mover.PathSpeed = speed;
            host.personalPauseActive = menu;
            host.personalPausePlayer = menu ? host.player : null;
            host.game.IsPaused = pause;
            var actions = host.input.ActiveActions;
            actions.InteractAction.Sample(move ? key : null);
            actions.Move.Vector = new Vector2(move ? 1 : 0, 0);
            host.Drive(cart, host.player);
            float expected = pause ? speed : move && !menu ? speed + .3f : speed < 3 ? speed - .08f : speed;
            Check(Math.Abs(cart.mover.PathSpeed - expected) < .0001f && cart.evacuations == (move && !menu && !pause ? 1 : 0),
                key + "/driver menu=" + menu + " speed=" + cart.mover.PathSpeed + " exits=" + cart.evacuations);
            Check(actions.InteractAction.WasPressed == move && actions.Move.Vector.x == (move ? 1 : 0), "menu retains input");
            host.Tick(.25f);
            Check(host.mineCartState.cartLeaveRequests == 0 && host.player.currentMineCart == cart, "promoted driver not passenger");
            if (menu) {
                var other = new PlayerController();
                cart.m_rider = other;
                host.Drive(cart, other);
                Check(cart.evacuations == 1, "other rider still reads input");
            }
        }

        public static int Run()
        {
            checks = failures = 0;
            MineCartController cart = new MineCartController();
            Instance = null;
            Check(MineCartLateUpdatePrefix(cart), "no-plugin/native-allowed");
            Check(cart.identityReads == 0, "no-plugin/no-cart-access");

            EtgMultiplayerPlugin direct = new EtgMultiplayerPlugin();
            Check(direct.RestateMirroredCartAppearance(cart), "no-session/direct-control-native-allowed");
            CheckDiagnostics(direct, cart, "no-session");

            cart = new MineCartController();
            Instance = new EtgMultiplayerPlugin();
            Check(MineCartLateUpdatePrefix(cart), "no-session/native-allowed");
            Check(cart.identityReads == 0, "no-session/restate-not-entered");
            Check(Instance.cartRestateCalls.Count == 0 && Instance.cartRestateLastFrame.Count == 0
                && Instance.cartRestateBails.Count == 0, "no-session/diagnostics-untouched");
            Check(Instance.cartRestateFrame.Count == 0 && Instance.cartRestateCount.Count == 0
                && Instance.cartAppearanceTicks == 0 && Instance.cartDepthWrites == 0 && Instance.wheelCalls == 0,
                "no-session/mirror-untouched");

            cart = new MineCartController();
            Instance = new EtgMultiplayerPlugin { sessionStarted = true };
            Check(MineCartLateUpdatePrefix(cart), "online-true/native-allowed");
            CheckDiagnostics(Instance, cart, "no-table");
            Check(Instance.cartAppearanceTicks == 0 && Instance.wheelCalls == 0,
                "online-true/no-mirror-work");

            cart = new MineCartController();
            Instance = new EtgMultiplayerPlugin { sessionStarted = true };
            Instance.cartRiders.Add(7, new List<int> { 1 });
            Check(!MineCartLateUpdatePrefix(cart), "online-false/native-skipped");
            CheckDiagnostics(Instance, cart, "restating");
            Check(Instance.cartAppearanceTicks == 1 && Instance.wheelCalls == 1,
                "online-false/existing-mirror-entered");
            Check(Instance.cartRestateFrame.Count == 1 && Instance.cartRestateFrame[7] == Time.frameCount
                && Instance.cartRestateCount.Count == 1 && Instance.cartRestateCount[7] == 1,
                "online-false/existing-mirror-recorded");
            Check(cart.sprite.HeightOffGround == -0.6f && cart.sprite.depthUpdates == 1
                && cart.childAnimator.sprite.HeightOffGround == -2.5f
                && cart.childAnimator.sprite.IsPerpendicular && cart.childAnimator.sprite.depthUpdates == 1,
                "online-false/existing-depth-writes");

            Heartbeat(false);
            Heartbeat(true);
            HeartbeatControls();
            EmptyBursts("single");
            EmptyBursts("two");
            EmptyBursts("late");
            Reboard();
            SwapBeforeOldCartUpdate();
            Passenger(0, Key.E);
            Passenger(1, InputControlType.Action1);
            foreach (float speed in new[] { 2f, 6f }) {
                DriverMenu(Key.E, speed, false, false);
                DriverMenu(Key.E, speed, true, true);
                DriverMenu(InputControlType.Action1, speed, true, true);
                DriverMenu(InputControlType.Action1, speed, false, true);
                DriverMenu(Key.E, speed, false, true, true);
            }
            Instance = null;
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
