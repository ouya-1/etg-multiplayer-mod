using System;
using System.Collections.Generic;
using System.Diagnostics;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
#if !ENV_TRAP_BASELINE
    public static class MasteryHiddenFloorRules
    {
        public static bool ShouldWakeSleepingTargetOnHost(bool host, bool active, bool resolved)
        { return host && active && !resolved; }
    }

    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int Value;
        public bool IsValid { get { return Value != 0; } }
        public bool Equals(PeerHandle other) { return Value == other.Value; }
    }
    public class PathMover { public bool IsUsingAlternateTargets; }
    public class PlayerController { public bool Ghost; }
    public class Projectile { public object Owner; }
    public class CollisionData { public Body OtherRigidbody; }
    public class Body { public Projectile projectile; }
    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Pow(float value, float exponent) { return (float)Math.Pow(value, exponent); }
    }
    public class SimpleSecretRoomTrigger : BraveBehaviour
    {
        public SecretRoom referencedSecretRoom;
        public SwitchRoom parentRoom;
        public SwitchAnimator spriteAnimator;
    }
    public class SwitchRoom { public void DeregisterInteractable(SimpleSecretRoomTrigger target) { } }
    public class SwitchAnimator { public void Play() { } }
    public class SecretRoom
    {
        public bool IsOpen;
        public int opens;
        public void OpenDoor() { IsOpen = true; opens++; }
    }
    public class InteractableDoorController : BraveBehaviour
    {
        public bool m_hasOpened;
        public bool usable = true;
        public bool IsValidForUse() { return usable; }
    }
    public class ComplexSecretRoomTrigger : BraveBehaviour { }
    public class InvisibleBridgeMaker : BraveBehaviour { }

#endif

    public partial class EtgMultiplayerPlugin
    {
#if !ENV_TRAP_BASELINE
        private sealed class PendingEnvironmentRequest
        {
            public byte[] packet;
            public int slot;
            public uint txn;
            public PeerHandle source;
            public float receivedAt;
            public float trapRetryAt;
            public byte trapAck;
            public bool trapDeferredToExternalQueue;
        }

        private sealed class EnvironmentState
        {
            public int id;
            public byte kind;
            public Vector2 position;
            public uint revision;
            public uint moduleShotHash;
            public int moduleTriggerFrame;
            public bool destroyed, terminalTrigger;
        }
        private sealed class Peer { public bool hasPos; public Vector3 netPos; }
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private const int EnvironmentFlipDirectionOffset = 26;
        private const float EnvironmentRequestTotalTimeout = 5f;
        private const int EnvironmentPacketSize = 40;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision, MsgEnvironmentAck = 0x85;
        private const byte EnvironmentAckApplied = 1, EnvironmentAckTerminal = 2, EnvironmentAckUnknown = 3,
            EnvironmentAckBusy = 4, BrazierActionBreak = TrapAndFuseRules.BrazierActionBreak;
        private bool IsClient, hosting = true, sessionStarted = true;
        private int replies, lastAck, environmentAcksSent;
        private readonly EnvironmentAttributionCore environmentAttribution = new EnvironmentAttributionCore();
        private static SimpleSecretRoomTrigger routedSimple;
        private static InteractableDoorController routedDoor;
        private static InvisibleBridgeMaker routedBridge;
        private static ComplexSecretRoomTrigger routedComplex;
        private static int routedDoorApplications, routedBridgeApplications;
        private int secretPublications;
        private static bool EnsureExtraTrapLookupCache() { return true; }
        private static readonly Func<Component, int> extraTrapNetworkId = item => EnvironmentId(EnvironmentTrap, item);
        private static class ExtraTrapLookupCache
        {
            internal static SimpleSecretRoomTrigger SimpleSecretSwitches { get { return routedSimple; } }
            internal static InteractableDoorController InteractableDoors { get { return routedDoor; } }
            internal static InvisibleBridgeMaker InvisibleBridges { get { return routedBridge; } }
            internal static T Find<T>(T candidate, int id, Vector2 position,
                float maxSq, bool includeSleeping, Func<Component, int> networkId) { return candidate; }
        }
        private static ComplexSecretRoomTrigger FindComplexSecretTrigger(int id, Vector2 position)
        {
            if (!Instance.IsClient) throw new Exception("Host requests must not look up a complex trigger");
            return routedComplex;
        }
        private static InvisibleBridgeMaker FindInvisibleBridge(int id, Vector2 position) { return routedBridge; }
        private byte ReplyEnvironmentTerminalState(int id, uint txn, PeerHandle source)
        {
            byte answer = environmentStates.ContainsKey(id) ? EnvironmentAckTerminal : EnvironmentAckBusy;
            SendEnvironmentAck(source, answer, txn, id, 0f);
            return answer;
        }
        private byte[] ack;
        private void SendWorldPacket(byte[] packet, PeerHandle source)
        {
            if (!IsClient) { replies++; lastAck = packet[6]; ack = packet; return; }
            Check(packet[4] == MsgEnvironmentState && packet[24] == EnvironmentTrapRequest && packet[25] == EnvironmentTrap
                && BitConverter.ToInt32(packet, 8) == 501, "trap request payload");
            dispatched.Add(new PendingEnvironmentRequest { packet = packet, slot = packet[5], txn = BitConverter.ToUInt32(packet, 12),
                receivedAt = Time.unscaledTime, source = new PeerHandle { Value = packet[5] } });
        }
        private void LogBoth(string text) { }
        private bool verboseLogs = false;
        private MineCartSwitch publishedMineSwitch;
        private readonly EtgMultiplayerEnvTransactionCursor environmentRequestCursor = new EtgMultiplayerEnvTransactionCursor();
        private readonly Dictionary<Projectile, int> remoteProjectileIds = new Dictionary<Projectile, int>();
        private EtgMultiplayerPlugin projectilesState { get { return this; } }
        private const byte mySlot = 2;
        private bool TransportReady = true, HasManualPeer = true;
        private static bool IsNetworkGhost(PlayerController owner) { return owner.Ghost; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private readonly List<PendingEnvironmentRequest> dispatched = new List<PendingEnvironmentRequest>();
        private const byte EnvironmentTruthChestUnsealed = 8, BigShotgunEnvironmentKind = 18;
        private readonly PeerHandle manualPeer = new PeerHandle { Value = 1 };
        private readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests = new Dictionary<uint, ClientEnvironmentRequest>();
        private readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
        private readonly List<uint> environmentAnsweredScratch = new List<uint>();
        private readonly HashSet<int> pendingUnlockedChestOpens = new HashSet<int>();
        private readonly Dictionary<int, int> chestIdAliases = new Dictionary<int, int>();
        private readonly Dictionary<int, Vector2> confirmedChestOpenPositions = new Dictionary<int, Vector2>();
        private float environmentSendTokens = EnvironmentSendBurst, environmentSendTokenAt;
        private int environmentRequestAcks, environmentRequestUnknown, environmentRequestExpired, environmentRequestRetries;
        private EtgMultiplayerPlugin replayQueue { get { return this; } }
        private void RecordPacedSend() { }
        private void ProfileRetry() { }
        private bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        private bool IsTerminalEnvironmentRequest(byte[] packet) { return false; }
        private bool IsBreakableEnvironmentKind(byte kind) { return false; }
        private bool BreakableInBackoff(byte kind, int id) { throw new NotSupportedException(); }
        private bool TryStartBreakableSend(byte[] packet, int id, ref uint txn, bool fromQueue = false) { return txn != 0; }
        private bool HasChestKeyEscrow(uint txn) { return false; }
        private ChestEnd ChestLedgerEnd(int id, byte kind) { throw new InvalidOperationException("trap queried chest state"); }
        private bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void CancelUnsentChestKeys(float now) { }
        private void SettleChestKey(uint txn, byte status) { }
        private void LogChestDiagThrottled(string key, string message) { throw new NotSupportedException(); }
        private void CompleteBigShotgun(uint txn, byte status) { throw new NotSupportedException(); }
        private void CompleteNpcPersonalVariant(uint txn, byte status) { throw new NotSupportedException(); }
        private void ApplyModuleRevisionAck(ClientEnvironmentRequest request, byte[] packet) { }
        private void ApplyChestAcquisition(byte[] packet, uint txn) { throw new InvalidOperationException("trap sent chest action"); }
        private void HandleChestPreviewAck(byte[] packet, uint txn) { throw new InvalidOperationException("trap sent chest preview"); }
        private void ClearPredictedCheeseEat(byte[] packet, int id) { }
        private void RecordKnownUnknownBreakable(byte[] packet, int id, bool timedOut = false) { throw new NotSupportedException(); }
        private void ReplayRejectedModuleTrigger(ClientEnvironmentRequest request) { throw new NotSupportedException(); }
        private void EnvironmentLogThrottled(string key, string message) { }
        private int switchPublications;
        private bool publishedAlternate;
        private void PublishMineCartSwitchState(MineCartSwitch target, bool alternate)
        {
            publishedMineSwitch = target;
            publishedAlternate = alternate;
            switchPublications++;
        }
        private static bool TryBurstFlamePipe(ForgeFlamePipeController target) { throw new NotSupportedException(); }
        private void PublishFlamePipeBurst(ForgeFlamePipeController target) { throw new NotSupportedException(); }
        private static bool TryDecodeBrazierAction(byte action, out bool broken, out float dx, out float dy)
        { return TrapAndFuseRules.TryDecodeBrazierAction(action, out broken, out dx, out dy); }
        private static bool ApplyBrazierBreak(BrazierController target)
        {
            target.specRigidbody.enabled = false;
            return true;
        }
        private static bool ApplyBrazierFlip(BrazierController target, Vector2 direction, bool native)
        {
            target.m_cachedFlipVector = direction;
            target.m_flipped = true;
            return true;
        }
        private static byte EncodeBrazierFlipVector(float dx, float dy)
        { return TrapAndFuseRules.EncodeBrazierFlipVector(dx, dy); }
        private BrazierController publishedBrazier;
        private byte publishedBrazierAction;
        private bool publishedBrazierTerminal;
        private void PublishBrazierState(BrazierController target, byte action, bool terminal)
        {
            publishedBrazier = target;
            publishedBrazierAction = action;
            publishedBrazierTerminal = terminal;
        }
        private AlarmMushroom startedAlarm;
        private int trapPublications;
        private void TryStartHostAlarmMushroom(AlarmMushroom target) { startedAlarm = target; }
        private void PublishEnvironmentState(EnvironmentState state, byte status)
        {
            if (state.kind != EnvironmentTrap || status != EnvironmentTriggered) throw new NotSupportedException();
            trapPublications++;
        }
        private void PublishSimpleSecretSwitch(SimpleSecretRoomTrigger target) { secretPublications++; }
        private bool replayingTrap = false;
        private int doorPublications;
        private static bool ApplyInteractableDoor(InteractableDoorController target)
        {
            routedDoorApplications++;
            target.m_hasOpened = true;
            return true;
        }
        private void PublishInteractableDoor(InteractableDoorController target) { doorPublications++; }
        private void AdvanceHostInvisibleBridge(InvisibleBridgeMaker target) { routedBridgeApplications++; }

        private static PendingEnvironmentRequest TrapRequest(int id, float x)
        {
            var request = new PendingEnvironmentRequest { packet = new byte[40], slot = 2, txn = (uint)id,
                receivedAt = Time.unscaledTime, source = new PeerHandle { Value = 2 } };
            BitConverter.GetBytes(id).CopyTo(request.packet, 8);
            BitConverter.GetBytes(x).CopyTo(request.packet, 16);
            return request;
        }

        private readonly EnvironmentTransactionLedger testLedger = new EnvironmentTransactionLedger();
        private bool ApplyAdmittedTrapRequest(PendingEnvironmentRequest request)
        {
            if (!testLedger.Contains(request.txn)) testLedger.Admit(request.txn, EnvironmentAckBusy);
            return TryApplyQueuedEnvironmentTrapRequest(request, testLedger);
        }

        private static void TestHostTrapRefresh()
        {
            Scene scene = NewTrapFloor();
            var root = new GameObject { scene = scene };
            scene.Roots.Add(root);
            Time.unscaledTime = 10f;
            var host = new EtgMultiplayerPlugin();
            host.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(80f, 0f, 0f) };
            Check(!host.ApplyAdmittedTrapRequest(TrapRequest(301, 80f)) && host.replies == 1
                && host.lastAck == EnvironmentAckBusy && scene.Scans == 1,
                "fresh cold miss reports busy and retains the queued request");
            BasicTrapController spawned = SpawnTrap<BasicTrapController>(root, 302, 80f);
            var pending = TrapRequest(302, 80f);
            Check(!host.ApplyAdmittedTrapRequest(pending) && host.replies == 1 && scene.Scans == 1
                && pending.trapRetryAt == trapIndexRefreshAt,
                "warm host miss defers instead of acknowledging an unseen trap");
            Time.unscaledTime = pending.trapRetryAt;
            Check(host.ApplyAdmittedTrapRequest(pending) && host.lastAck == EnvironmentAckApplied && spawned.Triggers == 1
                && host.environmentAttribution.Capture().Slot == 2
                && host.environmentAttribution.Capture().ExpiresAt == Time.unscaledTime + 4f && scene.Scans == 2,
                "one retry after expiry discovers and applies the original host request");
            var missing = TrapRequest(303, 100f);
            Check(!host.ApplyAdmittedTrapRequest(missing), "unknown warm host target defers once");
            Time.unscaledTime = missing.trapRetryAt;
            Check(!host.ApplyAdmittedTrapRequest(missing) && host.replies == 3 && scene.Scans == 3
                && host.lastAck == EnvironmentAckBusy, "unresolved retry stays live after the first refresh");
            BasicTrapController late = SpawnTrap<BasicTrapController>(root, 303, 100f);
            host.remotePlayers[2].netPos = new Vector3(100f, 0f, 0f);
            Time.unscaledTime = missing.trapRetryAt;
            Check(host.ApplyAdmittedTrapRequest(missing) && late.Triggers == 1
                && host.testLedger.StatusOf(missing.txn) == EnvironmentAckApplied, "same transaction resolves after the second refresh");
            var terminal = TrapRequest(304, 100f);
            host.environmentStates[304] = new EnvironmentState { destroyed = true };
            Check(host.ApplyAdmittedTrapRequest(terminal) && host.replies == 5 && scene.Scans == 4,
                "known destroyed object is answered without waiting for refresh");
            BasicTrapController tooFar = SpawnTrap<BasicTrapController>(root, 306, 120f);
            FloorTrapStartedPostfix(tooFar);
            var denied = TrapRequest(306, 120f);
            Check(host.ApplyAdmittedTrapRequest(denied) && tooFar.Triggers == 0 && host.lastAck == EnvironmentAckUnknown
                && host.testLedger.StatusOf(denied.txn) == EnvironmentAckUnknown, "denied ACK is retained for duplicate requests");
            var expired = TrapRequest(305, 100f);
            Time.unscaledTime += EnvironmentRequestTotalTimeout;
            Check(host.ApplyAdmittedTrapRequest(expired) && host.lastAck == EnvironmentAckUnknown
                && host.testLedger.StatusOf(expired.txn) == EnvironmentAckUnknown, "expired miss leaves no permanent busy ledger row");
        }

        private static void TestLateAlarmRequest()
        {
            Scene scene = NewTrapFloor();
            var root = new GameObject { scene = scene };
            scene.Roots.Add(root);
            var original = SpawnTrap<AlarmMushroom>(root, 501, 40f);
            var neighbor = SpawnTrap<AlarmMushroom>(root, 502, 41f);
            var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            var host = new EtgMultiplayerPlugin();
            host.remotePlayers[2] = new Peer { hasPos = true, netPos = original.transform.position };
            client.SendEnvironmentTrapRequest(original);
            var late = client.dispatched[0];
            host.PublishAlarmMushroomTriggered(original);
            root.Children.Remove(original);
            Time.unscaledTime += 3f;

            bool done = host.ApplyAdmittedTrapRequest(late);
            Check(done && host.lastAck == EnvironmentAckApplied && host.testLedger.StatusOf(late.txn) == EnvironmentAckApplied
                && host.replies == 1 && host.startedAlarm == null && host.trapPublications == 1,
                String.Format("retired alarm: done={0} ack={1} startedNeighbor={2}", done, host.lastAck, host.startedAlarm == neighbor));

            host.startedAlarm = null;
            var direct = TrapRequest(502, 41f);
            direct.packet = host.BuildEnvironmentTrapRequestPacket(502, new Vector2(41f, 0f), direct.txn);
            Check(host.ApplyAdmittedTrapRequest(direct) && host.startedAlarm == neighbor && host.lastAck == EnvironmentAckApplied,
                "the adjacent alarm still starts on its own request");
        }

        private static void TestCrushDoorRequests()
        {
            Scene scene = NewTrapFloor();
            var root = new GameObject { scene = scene };
            scene.Roots.Add(root);
            var door = SpawnTrap<ForgeCrushDoorController>(root, 501, 40f);
            var host = new EtgMultiplayerPlugin();
            host.remotePlayers[2] = new Peer { hasPos = true, netPos = door.transform.position };
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                if (attempt == 3) door.m_isCrushing = false; // Native cooldown completed.
                var request = TrapRequest(501, 40f);
                request.txn = (uint)attempt;
                request.packet = host.BuildEnvironmentTrapRequestPacket(501, new Vector2(40f, 0f), request.txn);
                Check(host.ApplyAdmittedTrapRequest(request) && host.replies == attempt
                    && host.testLedger.StatusOf(request.txn) == EnvironmentAckApplied,
                    "each crush door request receives an Applied reply");
                int cycles = attempt == 3 ? 2 : 1;
                uint revision = host.environmentStates[501].revision;
                Check(door.m_isCrushing && door.starts == cycles && host.trapPublications == cycles && revision == cycles,
                    String.Format("crush request {0}: starts={1}, publications={2}, revision={3}",
                        attempt, door.starts, host.trapPublications, revision));
            }
            var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            var replica = new ForgeCrushDoorController();
            Check(client.TryStartCrushDoor(replica) && client.TryStartCrushDoor(replica)
                && replica.starts == 1 && client.trapPublications == 0 && client.environmentStates.Count == 0,
                "client accepts duplicate replay without restarting or publishing");
        }

        private static void TestMineCartRequestWithoutMovers()
        {
            Scene scene = NewTrapFloor();
            var root = new GameObject { scene = scene };
            scene.Roots.Add(root);
            var target = SpawnTrap<MineCartSwitch>(root, 501, 40f);
            var host = new EtgMultiplayerPlugin();
            host.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(40f, 0f, 0f) };
            var request = TrapRequest(501, 40f);
            request.packet = host.BuildEnvironmentTrapRequestPacket(501, new Vector2(40f, 0f), request.txn);
            var movers = new List<PathMover>();
            target.room = new RoomHandler { components = movers };
            bool done = host.ApplyAdmittedTrapRequest(request);
            Check(!done && host.testLedger.StatusOf(request.txn) == EnvironmentAckBusy && host.replies == 0
                && host.switchPublications == 0 && request.trapRetryAt > Time.unscaledTime,
                String.Format("empty track: done={0} ack={1} publications={2}", done, request.trapAck, host.switchPublications));
            if (!done)
            {
                movers.Add(null);
                movers.Add(new PathMover());
                movers.Add(new PathMover());
                Time.unscaledTime = request.trapRetryAt;
                Check(host.ApplyAdmittedTrapRequest(request) && host.testLedger.StatusOf(request.txn) == EnvironmentAckApplied
                    && host.replies == 1 && host.switchPublications == 1 && host.publishedAlternate
                    && movers[1].IsUsingAlternateTargets && movers[2].IsUsingAlternateTargets,
                    "original hit toggles all available movers and publishes once on retry");
            }

            target.room = null;
            var expired = TrapRequest(501, 40f);
            expired.txn++;
            expired.packet = host.BuildEnvironmentTrapRequestPacket(501, new Vector2(40f, 0f), expired.txn);
            int publications = host.switchPublications;
            Check(!host.ApplyAdmittedTrapRequest(expired) && expired.trapAck == EnvironmentAckBusy,
                "a missing switch room must not consume the hit");
            Time.unscaledTime = expired.receivedAt + EnvironmentRequestTotalTimeout;
            Check(host.ApplyAdmittedTrapRequest(expired) && host.lastAck == EnvironmentAckUnknown
                && host.testLedger.StatusOf(expired.txn) == EnvironmentAckUnknown && host.switchPublications == publications,
                "unresolved switch expires without publishing a branch or acknowledging success");
        }

        private static void TestMineCartVolley()
        {
            Scene scene = NewTrapFloor();
            var root = new GameObject { scene = scene };
            scene.Roots.Add(root);
            var target = SpawnTrap<MineCartSwitch>(root, 501, 40f);
            var mover = new PathMover();
            target.room = new RoomHandler { components = new List<PathMover> { mover } };
            var host = new EtgMultiplayerPlugin();
            host.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(40f, 0f, 0f) };
            var player = new PlayerController();
            var collision = new CollisionData { OtherRigidbody = new Body { projectile = new Projectile { Owner = player } } };
            var saved = Instance;
            Instance = host;
            Check(MineCartSwitchCollisionPrefix(target, collision), "host keeps native collision");
            host.remoteProjectileIds.Add(collision.OtherRigidbody.projectile, 1);
            Check(!MineCartSwitchCollisionPrefix(target, collision), "host ignores replica collision");
            Check(MineCartSwitchCollisionPrefix(target, new CollisionData { OtherRigidbody = new Body() }), "non-projectile uses native path");
            var client = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionStarted = false };
            Check(MineCartSwitchCollisionPrefix(target, collision), "offline keeps native collision");
            client.sessionStarted = true;
            client.remoteProjectileIds.Add(collision.OtherRigidbody.projectile, 1);
            Check(!MineCartSwitchCollisionPrefix(target, collision), "replica does not toggle locally");
            collision.OtherRigidbody.projectile = new Projectile { Owner = new PlayerController { Ghost = true } };
            Check(!MineCartSwitchCollisionPrefix(target, collision), "ghost suppressed");
            collision.OtherRigidbody.projectile = new Projectile { Owner = new object() };
            Check(!MineCartSwitchCollisionPrefix(target, collision) && client.dispatched.Count == 0, "no unowned or replica uplink");
            var seen = new HashSet<uint>();
            foreach (float now in new[] { 22f, 22f, 22.05f, 22.1f })
            {
                Time.unscaledTime = now;
                collision.OtherRigidbody.projectile = new Projectile { Owner = player };
                Check(!MineCartSwitchCollisionPrefix(target, collision), "client waits for authoritative state");
                Check(client.dispatched.Count == seen.Count + 1, "one uplink per real collision");
                if (client.dispatched.Count <= seen.Count) continue;
                PendingEnvironmentRequest request = client.dispatched[seen.Count];
                Check(request.txn != 0 && seen.Add(request.txn), "different shots have different transaction IDs");
                Check(host.ApplyAdmittedTrapRequest(request) && host.publishedMineSwitch == target
                    && host.switchPublications == seen.Count && host.publishedAlternate == mover.IsUsingAlternateTargets
                    && mover.IsUsingAlternateTargets == (seen.Count % 2 != 0), "host flips and publishes once per admitted hit");
            }
            Check(seen.Count == 4 && !mover.IsUsingAlternateTargets, "four rapid hits return to the original branch");
            client = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            for (int shot = 0; shot < 5; shot++) MineCartSwitchCollisionPrefix(target, collision);
            Check(client.dispatched.Count == 4 && client.pendingEnvironmentSends.Count == 1, "fifth same-tick hit waits for budget");
            Time.unscaledTime += 0.1f;
            client.TickEnvironmentRequests();
            Check(client.dispatched.Count == 5 && client.pendingEnvironmentSends.Count == 0, "queued hit is sent after refill");
            var state = new byte[EnvironmentPacketSize];
            foreach (bool alternate in new[] { true, false })
            {
                state[EnvironmentFlipDirectionOffset] = TrapAndFuseRules.EncodeMineCartSwitchDirection(alternate);
                client.ReceiveState(501, EnvironmentTrap, EnvironmentTriggered, state);
                Check(client.pendingEnvironmentRequests.Count == 5, "switch state is not a transaction receipt");
            }
            for (int index = 0; index < client.dispatched.Count; index++)
            {
                if (index == 1) continue;
                host.SendEnvironmentAck(client.dispatched[index].source, EnvironmentAckApplied, client.dispatched[index].txn, 501, 0f);
                client.HandleEnvironmentAck(host.ack);
            }
            Time.unscaledTime += 0.4f;
            client.TickEnvironmentRequests();
            Check(client.dispatched.Count == 6 && client.dispatched[5].txn == client.dispatched[1].txn,
                "only the lost second hit retries, with its original transaction");
            host.SendEnvironmentAck(client.dispatched[1].source, EnvironmentAckApplied, client.dispatched[1].txn, 501, 0f);
            client.HandleEnvironmentAck(host.ack);
            Check(client.pendingEnvironmentRequests.Count == 0 && client.environmentRequestAcks == 5, "exact receipts retire all five hits");
            byte[] hanging = client.BuildEnvironmentTrapRequestPacket(501, new Vector2(), 6);
            hanging[24] = 9;
            client.RegisterEnvironmentRequest(hanging, 501, 6, Time.unscaledTime);
            client.ReceiveState(501, EnvironmentTrap, EnvironmentTriggered, state);
            Check(client.pendingEnvironmentRequests.Count == 0, "hanging object with the same action byte still completes");
            client.RegisterEnvironmentRequest(client.dispatched[0].packet, 501, client.dispatched[0].txn, Time.unscaledTime);
            state[EnvironmentFlipDirectionOffset] = 0;
            client.ReceiveState(501, EnvironmentTrap, EnvironmentTriggered, state);
            Check(client.pendingEnvironmentRequests.Count == 0, "ordinary trigger still clears the object");
            Instance = saved;
        }

        private static void TestDoorRejection()
        {
            NewTrapFloor();
            var position = new Vector3(40f, 0f, 0f);
            var door = new InteractableDoorController { EnvId = 501, transform = new Transform { position = position } };
            routedDoor = new InteractableDoorController { EnvId = 501, transform = door.transform, usable = false };
            routedDoorApplications = 0;
            var saved = Instance;
            var client = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            bool wasOpen;
            Check(!InteractableDoorInteractPrefix(door, new PlayerController(), out wasOpen) && !wasOpen
                && client.dispatched.Count == 1, "client requests a locally usable door without opening it");
            var host = Instance = new EtgMultiplayerPlugin();
            host.remotePlayers[2] = new Peer { hasPos = true, netPos = position };
            var request = client.dispatched[0];
            bool done = host.ApplyAdmittedTrapRequest(request);
            Check(done && host.lastAck == EnvironmentAckUnknown && host.testLedger.StatusOf(request.txn) == EnvironmentAckUnknown
                && host.replies == 1 && !routedDoor.m_hasOpened && routedDoorApplications == 0 && host.doorPublications == 0,
                String.Format("unusable door: ack={0} opens={1} publications={2}", host.lastAck, routedDoorApplications, host.doorPublications));

            routedDoor.usable = true;
            client.SendEnvironmentTrapRequest(door);
            Check(host.ApplyAdmittedTrapRequest(client.dispatched[1]) && host.lastAck == EnvironmentAckApplied
                && routedDoor.m_hasOpened && routedDoorApplications == 1 && host.doorPublications == 1,
                "a new request for a usable door opens and publishes it");
            client.SendEnvironmentTrapRequest(door);
            Check(host.ApplyAdmittedTrapRequest(client.dispatched[2]) && host.lastAck == EnvironmentAckApplied
                && host.replies == 3 && routedDoorApplications == 1 && host.doorPublications == 1,
                "an already open door acknowledges without applying twice");
            routedDoor = null;
            Instance = saved;
        }

        private static void TestSecretSwitchRequest()
        {
            NewTrapFloor();
            routedSimple = new SimpleSecretRoomTrigger { EnvId = 31, transform = new Transform { position = new Vector3(40f, 0f, 0f) } };
            var host = new EtgMultiplayerPlugin();
            host.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(10f, 0f, 0f) };
            var request = TrapRequest(31, 40f);
            request.packet = host.BuildEnvironmentTrapRequestPacket(31, new Vector2(40f, 0f), request.txn);
            bool done = host.ApplyAdmittedTrapRequest(request);
            Check(!done && host.testLedger.StatusOf(request.txn) == EnvironmentAckBusy && request.trapRetryAt > Time.unscaledTime
                && host.replies == 0 && host.secretPublications == 0,
                String.Format("unbound secret switch: done={0} ack={1} publications={2}", done, request.trapAck, host.secretPublications));
            var room = routedSimple.referencedSecretRoom = new SecretRoom();
            if (!done)
            {
                Time.unscaledTime = request.trapRetryAt;
                Check(host.ApplyAdmittedTrapRequest(request) && host.testLedger.StatusOf(request.txn) == EnvironmentAckApplied
                    && room.IsOpen && room.opens == 1 && host.secretPublications == 1 && host.replies == 1,
                    "the original ranged hit opens and publishes the newly bound secret room once");
            }

            var repeat = TrapRequest(31, 40f);
            repeat.txn++;
            repeat.packet = host.BuildEnvironmentTrapRequestPacket(31, new Vector2(40f, 0f), repeat.txn);
            Check(host.ApplyAdmittedTrapRequest(repeat) && host.lastAck == EnvironmentAckApplied
                && host.replies == 2 && room.opens == 1 && host.secretPublications == 1,
                "already open secret room acknowledges without reopening");
            routedSimple.referencedSecretRoom = null;
            var expired = TrapRequest(31, 40f);
            expired.txn += 2;
            expired.packet = host.BuildEnvironmentTrapRequestPacket(31, new Vector2(40f, 0f), expired.txn);
            Time.unscaledTime = expired.receivedAt + EnvironmentRequestTotalTimeout;
            Check(host.ApplyAdmittedTrapRequest(expired) && host.lastAck == EnvironmentAckUnknown
                && host.testLedger.StatusOf(expired.txn) == EnvironmentAckUnknown && host.secretPublications == 1,
                "unbound secret switch expires without publishing or confirming success");
            routedSimple = null;
        }

        private static void TestHostCrossTypeRouting()
        {
            Scene scene = NewTrapFloor();
            var root = new GameObject { scene = scene };
            scene.Roots.Add(root);
            var neighbor = SpawnTrap<MineCartSwitch>(root, 42, 39f);
            var mover = new PathMover();
            neighbor.room = new RoomHandler { components = new List<PathMover> { mover } };
            routedSimple = new SimpleSecretRoomTrigger { EnvId = 31, transform = new Transform { position = new Vector3(41f, 0f, 0f) } };
            routedDoor = new InteractableDoorController { EnvId = 40, transform = new Transform { position = new Vector3(40f, 0f, 0f) } };
            routedBridge = new InvisibleBridgeMaker { EnvId = 81, transform = new Transform { position = new Vector3(40f, 0f, 0f) } };
            var host = new EtgMultiplayerPlugin();
            host.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(40f, 0f, 0f) };
            foreach (int id in new[] { 40, 31, 81 })
            {
                Time.unscaledTime = trapIndexRefreshAt;
                bool active = id != 31;
                neighbor.gameObject.activeInHierarchy = active;
                mover.IsUsingAlternateTargets = false;
                host.publishedMineSwitch = null;
                routedSimple.referencedSecretRoom = new SecretRoom();
                routedDoor.m_hasOpened = false;
                routedDoorApplications = routedBridgeApplications = 0;
                bool applied = host.ApplyAdmittedTrapRequest(TrapRequest(id, 40f));
                int routedSimpleApplications = routedSimple.referencedSecretRoom.opens;
                Check(applied && host.lastAck == EnvironmentAckApplied
                    && routedDoorApplications == (id == 40 ? 1 : 0) && routedSimpleApplications == (id == 31 ? 1 : 0)
                    && routedBridgeApplications == (id == 81 ? 1 : 0) && neighbor.gameObject.activeInHierarchy == active
                    && !mover.IsUsingAlternateTargets && host.publishedMineSwitch == null,
                    String.Format("target {0}: door={1}, simple={2}, bridge={3}, mine 42 active={4}, toggled={5}, published={6}",
                        id, routedDoorApplications, routedSimpleApplications, routedBridgeApplications,
                        neighbor.gameObject.activeInHierarchy, mover.IsUsingAlternateTargets, host.publishedMineSwitch == neighbor));
            }
            mover.IsUsingAlternateTargets = false;
            host.publishedMineSwitch = null;
            Check(host.ApplyAdmittedTrapRequest(TrapRequest(99, 40f)) && routedSimple.referencedSecretRoom.opens == 1
                && routedDoorApplications == 0, "warm host falls back to the nearby simple switch");
            Check(host.ApplyAdmittedTrapRequest(TrapRequest(42, 40f)) && mover.IsUsingAlternateTargets
                && host.publishedMineSwitch == neighbor, "exact floor switch still wins");
            Time.unscaledTime = trapIndexRefreshAt;
            host.publishedMineSwitch = null;
            Check(host.ApplyAdmittedTrapRequest(TrapRequest(98, 40f)) && !mover.IsUsingAlternateTargets
                && host.publishedMineSwitch == neighbor, "fresh floor proximity wins when no ID matches");
            routedSimple = null;
            routedDoor = null;
            routedBridge = null;
        }

        private static void TestHostBrazierRouting()
        {
            foreach (byte action in new[] { TrapAndFuseRules.BrazierActionFlipEast, BrazierActionBreak })
            {
                Scene scene = NewTrapFloor();
                var root = new GameObject { scene = scene };
                scene.Roots.Add(root);
                var neighbor = SpawnTrap<MineCartSwitch>(root, 42, 39.5f);
                var mover = new PathMover();
                neighbor.room = new RoomHandler { components = new List<PathMover> { mover } };
                var host = new EtgMultiplayerPlugin();
                host.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(40f, 0f, 0f) };
                Time.unscaledTime = trapIndexRefreshAt;
                bool breaking = action == BrazierActionBreak;
                neighbor.gameObject.activeInHierarchy = !breaking;
                var missing = TrapRequest(100 + action, 40f);
                missing.packet = host.BuildEnvironmentTrapRequestPacket(100 + action, new Vector2(40f, 0f), missing.txn, action);
                bool done = host.ApplyAdmittedTrapRequest(missing);
                Check(!done && missing.trapAck == EnvironmentAckBusy && host.testLedger.StatusOf(missing.txn) == EnvironmentAckBusy
                    && missing.trapRetryAt > Time.unscaledTime && neighbor.gameObject.activeInHierarchy == !breaking
                    && !mover.IsUsingAlternateTargets && host.publishedMineSwitch == null,
                    String.Format("missing brazier action {0}: ack={1}, mine 42 active={2}, toggled={3}, published={4}",
                        action, missing.trapAck, neighbor.gameObject.activeInHierarchy, mover.IsUsingAlternateTargets,
                        host.publishedMineSwitch == neighbor));
                var brazier = SpawnTrap<BrazierController>(root, breaking ? 100 + action : 55, 41f);
                brazier.gameObject.activeInHierarchy = !breaking;
                brazier.specRigidbody = new GameObjectBody { enabled = true };
                if (!done)
                {
                    Time.unscaledTime = missing.trapRetryAt;
                    Check(host.ApplyAdmittedTrapRequest(missing) && host.lastAck == EnvironmentAckApplied
                        && host.testLedger.StatusOf(missing.txn) == EnvironmentAckApplied && brazier.gameObject.activeInHierarchy
                        && host.publishedBrazier == brazier && host.publishedBrazierAction == action
                        && host.publishedBrazierTerminal == breaking && brazier.m_flipped == !breaking
                        && brazier.specRigidbody.enabled == !breaking && neighbor.gameObject.activeInHierarchy == !breaking
                        && !mover.IsUsingAlternateTargets && host.publishedMineSwitch == null,
                        breaking ? "retry wakes and breaks the exact brazier" : "retry flips a nearby brazier despite a nearer switch");
                }

                Time.unscaledTime = trapIndexRefreshAt;
                brazier.gameObject.activeInHierarchy = false;
                var ordinary = TrapRequest(200 + action, 42f);
                Check(!host.ApplyAdmittedTrapRequest(ordinary) && ordinary.trapAck == EnvironmentAckBusy
                    && !brazier.gameObject.activeInHierarchy, "ordinary request skips a sleeping brazier");
            }
        }

        private static void TestHostModuleRouting()
        {
            foreach (bool blank in new[] { false, true })
            {
                Scene scene = NewTrapFloor();
                var root = new GameObject { scene = scene };
                scene.Roots.Add(root);
                var neighbor = SpawnTrap<MineCartSwitch>(root, 42, 39f);
                neighbor.gameObject.activeInHierarchy = !blank;
                var mover = new PathMover();
                neighbor.room = new RoomHandler { components = new List<PathMover> { mover } };
                var host = new EtgMultiplayerPlugin();
                host.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(blank ? 60f : 48f, 0f, 0f) };
                Time.unscaledTime = trapIndexRefreshAt;
                var request = TrapRequest(501, 40f);
                request.packet = host.BuildEnvironmentTrapRequestPacket(501, new Vector2(40f, 0f), request.txn);
                request.packet[27] = 1;
                if (blank) request.packet[36] = 1;
                bool done = host.ApplyAdmittedTrapRequest(request);
                Check(!done && request.trapAck == EnvironmentAckBusy && host.testLedger.StatusOf(request.txn) == EnvironmentAckBusy
                    && request.trapRetryAt > Time.unscaledTime && neighbor.gameObject.activeInHierarchy == !blank
                    && !mover.IsUsingAlternateTargets && host.publishedMineSwitch == null,
                    String.Format("missing module blank={0}: ack={1}, mine 42 active={2}, toggled={3}, published={4}",
                        blank, request.trapAck, neighbor.gameObject.activeInHierarchy, mover.IsUsingAlternateTargets,
                        host.publishedMineSwitch == neighbor));
                if (done) continue;

                var module = SpawnTrap<ProjectileTrapController>(root, 501, 40f);
                module.triggerMethod = BasicTrapController.TriggerMethod.Other;
                module.triggerOnBlank = true;
                Time.unscaledTime = request.trapRetryAt;
                Check(host.ApplyAdmittedTrapRequest(request) && host.lastAck == EnvironmentAckApplied && module.Triggers == 1
                    && !mover.IsUsingAlternateTargets && host.publishedMineSwitch == null,
                    blank ? "retry triggers the exact module at blank range" : "retry triggers the exact module at contact range");
            }
        }

        private static void TestClientCrossTypeRouting()
        {
            var saved = Instance;
            Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            Scene scene = NewTrapFloor();
            var root = new GameObject { scene = scene };
            scene.Roots.Add(root);
            var crush = SpawnTrap<ForgeCrushDoorController>(root, 42, 39f);
            SpawnTrap<ForgeFlamePipeController>(root, 43, 39f);
            SpawnTrap<AlarmMushroom>(root, 44, 39f);
            var mine = SpawnTrap<MineCartSwitch>(root, 45, 39f);
            var brazier = SpawnTrap<BrazierController>(root, 46, 39f);
            var point = new Vector2(40f, 0f);
            routedDoor = new InteractableDoorController { EnvId = 40 };
            routedSimple = new SimpleSecretRoomTrigger { EnvId = 31 };
            routedComplex = new ComplexSecretRoomTrigger { EnvId = 65 };
            foreach (int id in new[] { 40, 31, 65, 42, 43, 44, 99 })
            {
                // Ordinary client actions share the refresh stamp captured before the first lookup.
                Time.unscaledTime = trapIndexRefreshAt;
                float refresh = trapIndexRefreshAt;
                Component target = (Component)FindTrap(id, point) ?? (Component)FindHanging(id, point)
                    ?? (Component)FindCrushDoor(id, point, refresh) ?? (Component)cachedFlamePipes.FindExact(id, point, true)
                    ?? (Component)FindAlarmMushroom(id, point, refresh) ?? (Component)FindSimpleSecretSwitch(id, point)
                    ?? (Component)FindInteractableDoor(id, point) ?? FindComplexSecretTrigger(id, point);
                int actual = target == null ? 0 : extraTrapNetworkId(target);
                Check(id == 99 ? target == crush : actual == id,
                    String.Format("client ordinary trap {0} selected {1} after index refresh", id, actual));
                if (id == 99)
                    Check(FindFlamePipe(id, point, refresh) != null && cachedFlamePipes.FindExact(id, point, true) == null,
                        "only a marked pipe replay can use the nearby pipe after refresh");
                if (id == 40)
                {
                    Check(FindMineCartSwitch(id, point, refresh) == mine, "dedicated mine switch keeps proximity fallback");
                    Check(FindBrazier(id, point, refresh) == brazier, "dedicated brazier keeps proximity fallback");
                }
            }
            routedSimple = null;
            routedDoor = null;
            routedComplex = null;
            Instance = saved;
        }

        private static void TestBrazierBreakRetry()
        {
            foreach (byte flip in new[] { TrapAndFuseRules.BrazierActionFlipNorth, TrapAndFuseRules.BrazierActionFlipEast,
                TrapAndFuseRules.BrazierActionFlipSouth, TrapAndFuseRules.BrazierActionFlipWest })
            {
                var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
                uint flipTxn = client.ResolveEnvironmentTransaction();
                uint breakTxn = client.ResolveEnvironmentTransaction();
                client.DispatchEnvironmentRequest(client.BuildEnvironmentTrapRequestPacket(501, new Vector2(), flipTxn, flip), 501, flipTxn);
                client.DispatchEnvironmentRequest(client.BuildEnvironmentTrapRequestPacket(501, new Vector2(), breakTxn, BrazierActionBreak), 501, breakTxn);

                // The host received the flip, but the subsequent roll that broke the brazier was lost.
                var state = new byte[EnvironmentPacketSize];
                state[EnvironmentFlipDirectionOffset] = flip;
                client.ReceiveState(501, EnvironmentTrap, EnvironmentTriggered, state);
                Time.unscaledTime += EnvironmentRequestRetryInterval;
                client.TickEnvironmentRequests();
                Check(client.dispatched.Count == 3 && client.dispatched[2].txn == breakTxn
                    && client.dispatched[2].packet[EnvironmentFlipDirectionOffset] == BrazierActionBreak
                    && client.pendingEnvironmentRequests.Count == 1 && client.pendingEnvironmentRequests.ContainsKey(breakTxn),
                    String.Format("flip {0} must retry only the lost break: sends={1} pending={2}",
                        flip, client.dispatched.Count, client.pendingEnvironmentRequests.Count));

                if (flip == TrapAndFuseRules.BrazierActionFlipNorth)
                {
                    var host = new EtgMultiplayerPlugin();
                    host.SendEnvironmentAck(client.dispatched[1].source, EnvironmentAckApplied, breakTxn, 501, 0f);
                    client.HandleEnvironmentAck(host.ack);
                }
                else
                {
                    state[EnvironmentFlipDirectionOffset] = BrazierActionBreak;
                    client.ReceiveState(501, EnvironmentTrap, EnvironmentTriggered, state);
                }
                int sent = client.dispatched.Count;
                Time.unscaledTime += 1f;
                client.TickEnvironmentRequests();
                Check(client.pendingEnvironmentRequests.Count == 0 && client.dispatched.Count == sent,
                    "break state or matching receipt ends retries");
            }
        }

        private static void TestInvisibleBridgeRetry()
        {
            var host = new EtgMultiplayerPlugin();
            var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            var state = new byte[EnvironmentPacketSize];
            foreach (byte action in new byte[] { 30, 31, 59 })
            {
                uint txn = client.ResolveEnvironmentTransaction();
                byte[] request = client.BuildEnvironmentTrapRequestPacket(501, new Vector2(), txn);
                int first = client.dispatched.Count;
                client.DispatchEnvironmentRequest(request, 501, txn);
                if (host.ack != null) client.HandleEnvironmentAck(host.ack); // Duplicate receipt for the previous generation.
                // Drop the first uplink. Another player's damage regenerates the same bridge.
                state[EnvironmentFlipDirectionOffset] = action;
                client.ReceiveState(501, EnvironmentTrap, EnvironmentTriggered, state);
                Time.unscaledTime += EnvironmentRequestRetryInterval;
                client.TickEnvironmentRequests();
                Check(client.dispatched.Count == first + 2 && client.dispatched[first + 1].txn == txn,
                    "bridge action " + action + " must allow the lost damage request to retry with its original transaction");

                host.SendEnvironmentAck(client.dispatched[first].source, EnvironmentAckApplied, txn, 501, 0f);
                client.HandleEnvironmentAck(host.ack);
                int afterAck = client.dispatched.Count;
                Time.unscaledTime += 1f;
                client.TickEnvironmentRequests();
                Check(client.pendingEnvironmentRequests.Count == 0 && client.dispatched.Count == afterAck,
                    "bridge damage stops retrying after its receipt");
            }
            uint hatch = client.ResolveEnvironmentTransaction();
            client.DispatchEnvironmentRequest(client.BuildEnvironmentTrapRequestPacket(501, new Vector2(), hatch), 501, hatch);
            state[EnvironmentFlipDirectionOffset] = TrapAndFuseRules.GungeonEggActionHatch;
            client.ReceiveState(501, EnvironmentTrap, EnvironmentTriggered, state);
            Check(client.pendingEnvironmentRequests.Count == 0, "egg hatching still completes the object request");
        }

        private static void TestNewMineCartSwitchNearCachedSwitch()
        {
            Scene scene = NewTrapFloor();
            var root = new GameObject { scene = scene };
            scene.Roots.Add(root);
            Time.unscaledTime = 20f;
            MineCartSwitch existing = SpawnTrap<MineCartSwitch>(root, 401, 40f);
            var existingMover = new PathMover();
            existing.room = new RoomHandler { components = new List<PathMover> { existingMover } };
            Check(FindMineCartSwitch(401, new Vector2(40f, 0f)) == existing, "cache contains only switch A");
            MineCartSwitch spawned = SpawnTrap<MineCartSwitch>(root, 402, 41f);
            var spawnedMover = new PathMover();
            spawned.room = new RoomHandler { components = new List<PathMover> { spawnedMover } };
            Time.unscaledTime = 20.25f;
            var host = new EtgMultiplayerPlugin();
            host.remotePlayers[2] = new Peer { hasPos = true, netPos = new Vector3(41f, 0f, 0f) };
            var request = TrapRequest(402, 41f);
            Check(FindMineCartSwitch(402, new Vector2(41f, 0f)) == null, "client warm miss does not borrow switch A");
            Check(!host.ApplyAdmittedTrapRequest(request) && host.replies == 0 && host.publishedMineSwitch == null
                && host.testLedger.StatusOf(request.txn) == EnvironmentAckBusy
                && !existingMover.IsUsingAlternateTargets && !spawnedMover.IsUsingAlternateTargets && scene.Scans == 1,
                "warm miss for new B must not toggle nearby A or acknowledge Applied");
            Time.unscaledTime = request.trapRetryAt;
            Check(host.ApplyAdmittedTrapRequest(request) && host.lastAck == EnvironmentAckApplied
                && host.testLedger.StatusOf(request.txn) == EnvironmentAckApplied
                && host.publishedMineSwitch == spawned && spawnedMover.IsUsingAlternateTargets
                && !existingMover.IsUsingAlternateTargets && scene.Scans == 2, "refresh applies original B identity only");
            MineCartSwitch started = SpawnTrap<MineCartSwitch>(root, 403, 42f);
            var startedMover = new PathMover();
            started.room = new RoomHandler { components = new List<PathMover> { startedMover } };
            FloorTrapStartedPostfix(started);
            FloorTrapStartedPostfix(started);
            Check(FindMineCartSwitch(403, new Vector2(42f, 0f)) == started && host.ApplyAdmittedTrapRequest(TrapRequest(403, 42f))
                && host.publishedMineSwitch == started && startedMover.IsUsingAlternateTargets
                && spawnedMover.IsUsingAlternateTargets && !existingMover.IsUsingAlternateTargets && scene.Scans == 2,
                "native Start indexes an exact neighbor immediately with no scene refresh");
        }
#endif

        private static Scene NewTrapFloor()
        {
            var scene = new Scene();
            GameManager.Instance.Dungeon = new Dungeon();
            GameManager.Instance.Dungeon.gameObject.scene = scene;
            return scene;
        }

        private static T SpawnTrap<T>(GameObject root, int id, float x) where T : BraveBehaviour, new()
        {
            var target = new T { EnvId = id, transform = new Transform { position = new Vector3(x, 0f, 0f) } };
            target.gameObject.scene = root.scene;
            root.Children.Add(target);
            return target;
        }

        private static int ProbeSeven(int id, Vector2 position)
        {
            return (FindTrap(id, position) != null ? 1 : 0)
                + (FindHanging(id, position) != null ? 1 : 0)
                + (FindCrushDoor(id, position) != null ? 1 : 0)
                + (FindMineCartSwitch(id, position) != null ? 1 : 0)
                + (FindFlamePipe(id, position) != null ? 1 : 0)
                + (FindBrazier(id, position) != null ? 1 : 0)
                + (FindAlarmMushroom(id, position) != null ? 1 : 0);
        }

        public static int RunTrapIndexTests()
        {
            TestEnvironmentTrapIndex();
#if !ENV_TRAP_BASELINE
            NewTrapFloor();
            var extra = new Scene();
            var root = new GameObject { scene = extra };
            extra.Roots.Add(root);
            GameObject.Rooms = root;
            var trap = SpawnTrap<BasicTrapController>(root, 720, 40f);
            Check(FindTrap(720, new Vector2(40f, 0f)) == trap, "additional scene supplies trap");
            var late = SpawnTrap<BasicTrapController>(root, 721, 40f);
            FloorTrapStartedPostfix(late);
            Check(FindTrap(721, new Vector2(40f, 0f)) == late, "new trap registered without refresh");
            var unrelated = SpawnTrap<BasicTrapController>(new GameObject { scene = new Scene() }, 722, 40f);
            FloorTrapStartedPostfix(unrelated);
            Check(FindTrap(722, new Vector2(40f, 0f)) == null, "ignore unrelated scene start");
            GameObject.Rooms = null;
#endif
            Console.WriteLine("ENVIRONMENT-TRAP-INDEX checks=" + checks + " failures=" + failures);
            return failures;
        }

        private static void TestEnvironmentTrapIndex()
        {
#if !ENV_TRAP_BASELINE
            ClearTrapLookupCaches();
            Scene scene = NewTrapFloor();
            var root = new GameObject { scene = scene };
            scene.Roots.Add(root);
            BasicTrapController basic = SpawnTrap<BasicTrapController>(root, 101, 10f);
            HangingObjectController hanging = SpawnTrap<HangingObjectController>(root, 102, 20f);
            ForgeCrushDoorController door = SpawnTrap<ForgeCrushDoorController>(root, 103, 30f);
            MineCartSwitch mine = SpawnTrap<MineCartSwitch>(root, 104, 40f);
            ForgeFlamePipeController pipe = SpawnTrap<ForgeFlamePipeController>(root, 105, 50f);
            BrazierController brazier = SpawnTrap<BrazierController>(root, 106, 60f);
            AlarmMushroom alarm = SpawnTrap<AlarmMushroom>(root, 107, 70f);
            Time.unscaledTime = 0f;
            UnityEngine.Object.GlobalScans = 0;
            Check(ProbeSeven(999, new Vector2()) == 0 && scene.Scans == 1 && scene.RootVisits == 1
                && UnityEngine.Object.GlobalScans == 0, "one cold scene walk, no seven typed scans");
            for (int index = 0; index < 64; index++)
                Check(ProbeSeven(999 + index, new Vector2()) == 0, "rotating miss at time zero " + index);
            Check(scene.Scans == 1, "cooldown shared across different IDs and types at time zero");
            Check(FindTrap(101, new Vector2(18f, 0f)) == basic
                && FindTrap(101, new Vector2(18.01f, 0f)) == null && FindTrap(998, new Vector2(10f, 0f)) == null,
                "basic exact-only with inclusive eight-unit gate");
            Check(FindHanging(102, new Vector2(12f, 0f)) == hanging && FindHanging(102, new Vector2(11.99f, 0f)) == null,
                "hanging exact-only with inclusive eight-unit gate");
            Check(FindCrushDoor(103, new Vector2()) == door && FindMineCartSwitch(104, new Vector2()) == mine
                && FindFlamePipe(105, new Vector2()) == pipe && FindBrazier(106, new Vector2()) == brazier
                && FindAlarmMushroom(107, new Vector2()) == alarm && scene.Scans == 1, "all five nearest-enabled types accept exact IDs without a distance gate");
            float previousRefreshAt = trapIndexRefreshAt;
            Time.unscaledTime = 0.5f;
            Check(FindCrushDoor(0x999, new Vector2(28f, 0f), previousRefreshAt) == door
                && FindCrushDoor(0x999, new Vector2(27.99f, 0f), previousRefreshAt) == null
                && FindMineCartSwitch(0x999, new Vector2(38f, 0f), previousRefreshAt) == mine
                && FindFlamePipe(0x999, new Vector2(48f, 0f), previousRefreshAt) == pipe
                && FindBrazier(0x999, new Vector2(58f, 0f), previousRefreshAt) == brazier
                && FindAlarmMushroom(0x999, new Vector2(68f, 0f), previousRefreshAt) == alarm && scene.Scans == 2,
                "fresh discovery permits the existing two-unit position fallback only when no indexed identity exists");
            Check(FindCrushDoor(104, new Vector2(29f, 0f), previousRefreshAt) == null,
                "fresh lookup cannot substitute a nearby door for an indexed switch ID");

            mine.gameObject.activeInHierarchy = false;
            Check(FindMineCartSwitch(104, new Vector2(40f, 0f)) == null && !mine.gameObject.activeInHierarchy,
                "client ignores sleeping traps");
            Check(FindFloorTrap(cachedMineCartSwitches, 104, new Vector2(40f, 0f), true) == mine
                && mine.gameObject.activeInHierarchy && scene.Scans == 2, "host wakes indexed sleeping trap without a Resources sweep");
            door.destroyed = true;
            basic.EnvId = 108;
            basic.transform.position = new Vector3(11f, 0f, 0f);
            AlarmMushroom spawned = SpawnTrap<AlarmMushroom>(root, 109, 90f);
            Time.unscaledTime = 0.99f;
            Check(FindCrushDoor(103, new Vector2(30f, 0f)) == null && FindTrap(101, new Vector2(10f, 0f)) == null,
                "dead and identity-changed cache entries are not returned");
            Check(FindAlarmMushroom(109, new Vector2(90f, 0f)) == null && scene.Scans == 2,
                "new object does not bypass the shared cooldown");
            Time.unscaledTime = 1f;
            Check(FindAlarmMushroom(109, new Vector2(90f, 0f)) == spawned && FindTrap(108, new Vector2(11f, 0f)) == basic
                && scene.Scans == 3, "refresh discovers new and moved targets with one scan");

            Scene nextScene = NewTrapFloor();
            var nextRoot = new GameObject { scene = nextScene };
            nextScene.Roots.Add(nextRoot);
            Check(ProbeSeven(109, new Vector2(90f, 0f)) == 0 && nextScene.Scans == 1, "floor change drops old objects and bypasses cooldown");
            BrazierController replacement = SpawnTrap<BrazierController>(nextRoot, 106, 60f);
            ClearTrapLookupCaches();
            Check(FindBrazier(106, new Vector2(60f, 0f)) == replacement && nextScene.Scans == 2, "floor reset also clears same-dungeon cooldown");
            MineCartSwitch firstMine = SpawnTrap<MineCartSwitch>(nextRoot, 104, 40f);
            MineCartSwitch lastMine = SpawnTrap<MineCartSwitch>(nextRoot, 104, 41f);
            ForgeCrushDoorController firstDoor = SpawnTrap<ForgeCrushDoorController>(nextRoot, 103, 30f);
            ForgeCrushDoorController lastDoor = SpawnTrap<ForgeCrushDoorController>(nextRoot, 103, 31f);
            nextRoot.Children.Reverse();
            ClearTrapLookupCaches();
            Check(FindMineCartSwitch(104, new Vector2()) == firstMine && FindCrushDoor(103, new Vector2()) == lastDoor,
                "duplicate exact IDs retain native first/last instance order independent of hierarchy order");
            firstMine.destroyed = true;
            lastDoor.gameObject.activeInHierarchy = false;
            Check(FindMineCartSwitch(104, new Vector2()) == lastMine && FindCrushDoor(103, new Vector2()) == firstDoor,
                "same ID still resolves to a surviving active candidate");
            TestHostTrapRefresh();
            TestLateAlarmRequest();
            TestCrushDoorRequests();
            TestNewMineCartSwitchNearCachedSwitch();
            TestMineCartRequestWithoutMovers();
            TestMineCartVolley();
            TestBrazierBreakRetry();
            TestInvisibleBridgeRetry();
            TestDoorRejection();
            TestSecretSwitchRequest();
            TestHostCrossTypeRouting();
            TestHostBrazierRouting();
            TestHostModuleRouting();
            TestClientCrossTypeRouting();
#endif
        }

        public static int RunTrapIndexBenchmark(bool baseline)
        {
            var bytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            Scene scene = NewTrapFloor();
            for (int room = 0; room < 24; room++)
            {
                var root = new GameObject { scene = scene };
                scene.Roots.Add(root);
                for (int prop = 0; prop < 32; prop++) SpawnTrap<BraveBehaviour>(root, 0, 0f);
                if (room >= 8) continue;
                SpawnTrap<BasicTrapController>(root, 100 + room, 10f);
                SpawnTrap<HangingObjectController>(root, 200 + room, 20f);
                SpawnTrap<ForgeCrushDoorController>(root, 300 + room, 30f);
                SpawnTrap<MineCartSwitch>(root, 400 + room, 40f);
                SpawnTrap<ForgeFlamePipeController>(root, 500 + room, 50f);
                SpawnTrap<BrazierController>(root, 600 + room, 60f);
                SpawnTrap<AlarmMushroom>(root, 700 + room, 70f);
            }
            Time.unscaledTime = 10f;
            Vector2 missingPosition = new Vector2();
            var timer = new Stopwatch();
            ProbeSeven(900, missingPosition);
            ClearTrapLookupCaches();
            scene.Scans = scene.RootVisits = UnityEngine.Object.GlobalScans = 0;
            if (ProbeSeven(900, missingPosition) != 0) return 1;
            int cold = scene.Scans + UnityEngine.Object.GlobalScans;
            timer.Start();
            timer.Stop();
            long before = bytes();
            timer.Restart();
            int matches = 0;
            for (int sample = 0; sample < 30000; sample++)
            {
                Time.unscaledTime = 10f + sample / 6000f;
                matches += ProbeSeven(900 + (sample % 64), missingPosition);
            }
            timer.Stop();
            long allocated = bytes() - before;
            Console.WriteLine("TRAP-MISS cold={0} typed={1} floor={2} roots={3} bytes={4} ms={5:F3}", cold,
                UnityEngine.Object.GlobalScans, scene.Scans, scene.RootVisits, allocated, timer.Elapsed.TotalMilliseconds);
            if (matches != 0 || cold != (baseline ? 7 : 1) || (baseline ? allocated <= 0
                : allocated != 0 || scene.Scans < 1 || scene.Scans > 4 || UnityEngine.Object.GlobalScans != 0)) return 2;

            Vector2 hitPosition = new Vector2(10f, 0f);
            FindTrap(100, hitPosition);
            before = bytes();
            timer.Restart();
            for (int sample = 0; sample < 100000; sample++)
                if (FindTrap(100, hitPosition) != null) matches++;
            timer.Stop();
            allocated = bytes() - before;
            Console.WriteLine("TRAP-HIT hits={0} bytes={1} ms={2:F3}", matches, allocated, timer.Elapsed.TotalMilliseconds);
            if (matches != 100000 || allocated != 0) return 3;

            int scansBefore = UnityEngine.Object.GlobalScans + scene.Scans;
            Vector2 nearSwitch = new Vector2(41f, 0f);
            FindMineCartSwitch(1999, nearSwitch);
            before = bytes();
            timer.Restart();
            int wrong = 0;
            for (int sample = 0; sample < 30000; sample++)
                if (FindMineCartSwitch(1999, nearSwitch) != null) wrong++;
            timer.Stop();
            allocated = bytes() - before;
            int scans = UnityEngine.Object.GlobalScans + scene.Scans - scansBefore - (baseline ? 1 : 0);
            Console.WriteLine("TRAP-NEAR-MISS wrong={0} scans={1} bytes={2} ms={3:F3}", wrong, scans, allocated, timer.Elapsed.TotalMilliseconds);
            return baseline ? (wrong == 30000 && scans == 30000 && allocated > 0 ? 0 : 4)
                : (wrong == 0 && scans <= 1 && allocated == 0 ? 0 : 4);
        }
    }
}
