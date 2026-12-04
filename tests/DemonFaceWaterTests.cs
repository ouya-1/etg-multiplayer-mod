using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public class Component { public Transform transform = new Transform(); }
    public class Transform { public Vector3 position; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
    }
    public static class Time { public static float unscaledTime = 10f; }
}
public struct IntVector2 { public int x, y; public static readonly IntVector2 Zero = new IntVector2(); }
namespace Dungeonator
{
    public class RoomHandler { public RoomArea area = new RoomArea(); }
    public class RoomArea { public IntVector2 basePosition; }
    public class Dungeon
    {
        public readonly RoomHandler Room = new RoomHandler();
        private readonly List<Action> rewards = new List<Action>();
        private float elapsed;
        public void Schedule(Action reward) { rewards.Add(reward); }
        public int PendingRewards { get { return rewards.Count; } }
        public void Advance(float seconds)
        {
            elapsed += seconds;
            if (elapsed < 0.5f) return;
            foreach (Action reward in rewards) reward();
            rewards.Clear();
        }
    }
}
public static class RoomLookup
{
    public static RoomHandler GetAbsoluteRoom(this Vector3 value) { return GameManager.Instance.Dungeon.Room; }
}
public class GameManager { public static GameManager Instance; public Dungeon Dungeon = new Dungeon(); }
public class FlippableCover : Component { }
public class DemonFaceController : Component
{
    private bool m_hasDrunkDeeplyFromTheSweetSweetWaters;
    public int Starts, NativeCalls, Rewards, PlayerEntries;
    public bool Drunk { get { return m_hasDrunkDeeplyFromTheSweetSweetWaters; } }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Start() { Starts++; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void HandleTrigger(int damageTypes, bool player)
    {
        if (player) PlayerEntries++;
        else if ((damageTypes & 32) != 0) HitWithWater();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void HandleBeam(int damageTypes) { if ((damageTypes & 32) != 0) HitWithWater(); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void HitWithWater()
    {
        NativeCalls++;
        if (m_hasDrunkDeeplyFromTheSweetSweetWaters) return;
        m_hasDrunkDeeplyFromTheSweetSweetWaters = true;
        GameManager.Instance.Dungeon.Schedule(delegate { Rewards++; });
    }
}
namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0x4D475445; }
    internal struct FireplaceEvent { internal int Slot; }
    internal struct KickableEvent { internal int Slot; }
    internal static class FireplaceWire
    {
        internal const byte EnvironmentKind = 9;
        internal static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out FireplaceEvent value)
        { value = new FireplaceEvent(); throw new InvalidOperationException("Unexpected fireplace route"); }
    }
    internal static class KickableWire
    {
        internal const byte EnvironmentKind = 10;
        internal static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out KickableEvent value)
        { value = new KickableEvent(); throw new InvalidOperationException("Unexpected kickable route"); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private byte ApplyNpcBlocknerRequest(byte[] packet, int slot)
        { throw new NotSupportedException("Blockner requests are outside the water fixture."); }
        private sealed class NpcPersonalVariant { public int source; }
        private static bool IsNpcPersonalReward(Component component) { return false; }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection)
        { throw new NotSupportedException("Personal NPC request is outside the water fixture."); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant variant, Guid owner)
        { throw new NotSupportedException("Personal NPC execution is outside the water fixture."); }
        private void CompleteNpcPersonalVariant(uint request, byte outcome)
        { throw new NotSupportedException("Personal NPC acknowledgement is outside the water fixture."); }
        public static EtgMultiplayerPlugin Instance;
        private const uint Magic = WireProtocol.Magic;
        private const float FireplacePositionWaitSeconds = 0.5f;
        private bool IsClient, hosting, sessionStarted = true, TransportReady = true, HasManualPeer = true, ready = true;
        private byte mySlot;
        private int hostFloorCounter = 1;
        private uint sessionEpoch = 1;
        private GameManager manager = new GameManager();
        private readonly List<DemonFaceWaterBinding> savedBindings = new List<DemonFaceWaterBinding>();
        private struct PeerHandle { public int Value; public bool IsValid { get { return Value > 0; } } }
        private sealed class Peer
        {
            public Guid participantId;
            public int assignedSlot = 1, environmentInFlight;
            public uint connectionGeneration = 1;
            public PeerHandle handle = new PeerHandle { Value = 2 };
            public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }
        private PeerHandle manualPeer = new PeerHandle { Value = 1 };
        private readonly List<byte[]> sent = new List<byte[]>(), broadcasts = new List<byte[]>();
        private readonly System.Diagnostics.Stopwatch profileClock = System.Diagnostics.Stopwatch.StartNew();
        private bool EnvironmentSceneReady() { return ready; }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private void EnvironmentLogThrottled(string key, string message) { }
        private static double ProfileSeconds(long ticks) { return (double)ticks / System.Diagnostics.Stopwatch.Frequency; }
        private void PerfDeferredWork(double elapsed, string name) { }
        private void PerfBusinessApplied(float startedAt, string name) { }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool IsEnvironmentDirection(byte value) { throw new InvalidOperationException("Unexpected flip route"); }
        private static int KickableEnvironmentId(Component value) { throw new InvalidOperationException("Unexpected kickable identity"); }
        private static int TableId(FlippableCover value) { throw new InvalidOperationException("Unexpected table identity"); }
        private int FrozenEnvironmentIdOf(byte kind, Component value) { throw new InvalidOperationException("Unexpected frozen identity"); }
        private byte ApplyFireplaceRequest(byte[] packet, int slot, bool wait) { throw new InvalidOperationException("Unexpected fireplace apply"); }
        private byte ApplyKickableRequest(byte[] packet, int slot) { throw new InvalidOperationException("Unexpected kickable apply"); }
        // Explicit unrelated-family boundaries: the real queue must never route a water packet here.
        private byte ApplyTorchRequest(TorchEvent value) { throw new NotSupportedException("Torch native apply is not tested by this fixture"); }
        private const byte EnvironmentTruthChestUnsealed = 8;
        private byte ApplyTruthChestRequest(int id)
        { throw new NotSupportedException("Truth chest requests are outside the demon face water fixture."); }
        private void HandleCursePotRequest(byte[] packet, Peer connection) { throw new NotSupportedException("CursePot route is not tested by this fixture"); }
        private byte ApplyEnvironmentRequest(byte[] packet, int slot, uint transaction, PeerHandle source)
        { throw new InvalidOperationException("Unexpected generic apply"); }
        private bool EnvironmentRequestAnswersWithoutWork(int id, byte kind) { throw new InvalidOperationException("Unexpected generic fast path"); }
        private byte ReplyEnvironmentTerminalState(int id, uint transaction, PeerHandle source)
        { throw new InvalidOperationException("Unexpected generic terminal"); }
        private const byte EnvironmentLedgerRetryable = 5;
        private void SettleChestKey(uint txn, byte status) { }
        private bool HasChestKeyEscrow(uint txn) { return false; }
        private void CancelUnsentChestKeys(float now) { }
        private bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        private static int checks, failures;
        private static void Check(bool passed, string name)
        { checks++; if (!passed) failures++; Console.WriteLine((passed ? "PASS " : "FAIL ") + name); }
        private static void Activate(EtgMultiplayerPlugin next)
        {
            if (Instance != null)
            {
                Instance.savedBindings.Clear();
                Instance.savedBindings.AddRange(demonFaceWaterBindings);
            }
            demonFaceWaterBindings.Clear();
            demonFaceWaterBindings.AddRange(next.savedBindings);
            Instance = next;
            GameManager.Instance = next.manager;
        }
        private static EtgMultiplayerPlugin World(bool client)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client, mySlot = client ? (byte)1 : (byte)0 };
            Activate(plugin);
            return plugin;
        }
        private static DemonFaceController Face()
        {
            DemonFaceController face = new DemonFaceController();
            face.transform.position = new Vector3(11f, 14f, 0f);
            face.Start();
            return face;
        }
        private static DemonFaceWaterEvent Event(int id, uint sequence, bool request)
        { return new DemonFaceWaterEvent { Id = id, Sequence = sequence, X = 11f, Y = 14f, Slot = request ? (byte)1 : (byte)0, Request = request }; }
        private static void WireCases()
        {
            foreach (bool request in new[] { true, false })
            {
                byte[] packet = DemonFaceWaterWire.Build(Event(7, 9, request), ProtocolRevision);
                Check(DemonFaceWaterWire.Valid(packet, ProtocolRevision), "wire-valid-" + request);
                DemonFaceWaterEvent value = DemonFaceWaterWire.Read(packet);
                Check(value.Id == 7 && value.Sequence == 9 && value.X == 11f && value.Y == 14f
                    && value.Request == request && value.Slot == (request ? 1 : 0), "wire-roundtrip-" + request);
                foreach (int offset in new[] { 0, 4, 6, 7, 8, 12, 24, 25 }.Concat(Enumerable.Range(26, 14)))
                {
                    byte[] invalid = (byte[])packet.Clone();
                    invalid[offset] = offset == 8 || offset == 12 ? (byte)0
                        : offset == 7 ? (byte)(ProtocolRevision - 1) : (byte)255;
                    Check(!DemonFaceWaterWire.Valid(invalid, ProtocolRevision), "wire-reject-offset-" + request + "-" + offset);
                }
                foreach (byte slot in request ? new byte[] { 0, 4 } : new byte[] { 1, 3 })
                {
                    byte[] invalid = (byte[])packet.Clone(); invalid[5] = slot;
                    Check(!DemonFaceWaterWire.Valid(invalid, ProtocolRevision), "wire-reject-slot-" + request + "-" + slot);
                }
                foreach (float number in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    byte[] invalid = (byte[])packet.Clone(); Array.Copy(BitConverter.GetBytes(number), 0, invalid, 16, 4);
                    Check(!DemonFaceWaterWire.Valid(invalid, ProtocolRevision), "wire-reject-coordinate-" + request + "-" + number);
                }
            }
            Check(!DemonFaceWaterWire.Valid(null, ProtocolRevision) && !DemonFaceWaterWire.Valid(new byte[39], ProtocolRevision)
                && !DemonFaceWaterWire.Valid(new byte[41], ProtocolRevision), "wire-reject-size");
        }
        private static void FamilyIsolationCases()
        {
            Check(DemonFaceWaterWire.EnvironmentKind == 15 && EnvironmentCursePot == 13
                && TorchWire.EnvironmentKind == 14, "families-water15-curse13-torch14");
            foreach (bool request in new[] { true, false })
            {
                byte[] water = DemonFaceWaterWire.Build(Event(7, 9, request), ProtocolRevision);
                byte[] torch = TorchWire.Build(new TorchEvent { Id = 7, Revision = 9, X = 11, Y = 14,
                    Slot = request ? (byte)1 : (byte)0, Request = request, Lit = true }, ProtocolRevision);
                Check(FixtureEnvironmentShape(water) && !TorchWire.Valid(water, ProtocolRevision),
                    "families-mod-water-not-torch-" + request);
                Check(FixtureEnvironmentShape(torch) && !DemonFaceWaterWire.Valid(torch, ProtocolRevision),
                    "families-mod-torch-not-water-" + request);
                water[38] = 1; torch[38] = 1;
                Check(!FixtureEnvironmentShape(water), "families-mod-reject-malformed-water-" + request);
                Check(!FixtureEnvironmentShape(torch), "families-mod-retain-torch-validation-" + request);
            }
        }
        private static void SharedRewardCases()
        {
            EtgMultiplayerPlugin host = World(false); DemonFaceController hostFace = Face();
            EtgMultiplayerPlugin client = World(true); DemonFaceController clientFace = Face();
            clientFace.HandleTrigger(32, false);
            Check(clientFace.NativeCalls == 0 && !clientFace.Drunk && client.manager.Dungeon.PendingRewards == 0, "client-water-no-local-roll");
            Check(client.sent.Count == 1 && client.pendingEnvironmentRequests.Count == 1, "client-water-actual-dispatch");
            clientFace.HandleTrigger(32, false);
            Check(client.sent.Count == 1, "client-water-pending-dedup");
            if (client.sent.Count == 0) return;
            byte[] request = client.sent[0];
            Check(DemonFaceWaterWire.Valid(request, ProtocolRevision), "client-water-valid-packet");
            Peer peer = new Peer(); Activate(host);
            host.HandleEnvironmentRequest(request, peer);
            Check(hostFace.NativeCalls == 0 && peer.environmentLedger.StatusOf(1) == EnvironmentAckBusy, "host-admission-not-execution");
            host.HandleEnvironmentRequest(request, peer);
            Check(host.pendingHostEnvironmentCount == 1 && host.sent.Last()[6] == EnvironmentAckBusy, "host-pending-duplicate-busy");
            host.TickHostEnvironmentRequests();
            Check(hostFace.NativeCalls == 1 && hostFace.Drunk && host.manager.Dungeon.PendingRewards == 1, "host-drain-original-once");
            Check(hostFace.Rewards == 0, "host-drain-drunk-is-not-spawned");
            Check(host.broadcasts.Count == 1 && host.sent.Last()[6] == EnvironmentAckApplied, "host-drain-state-and-ack");
            Check(peer.environmentLedger.StatusOf(1) == EnvironmentAckApplied && peer.environmentInFlight == 0, "host-drain-ledger-committed");
            host.manager.Dungeon.Advance(0.49f); Check(hostFace.Rewards == 0, "fake-reward-before-delay");
            host.manager.Dungeon.Advance(0.02f); Check(hostFace.Rewards == 1, "host-drain-fake-reward-after-delay");
            host.HandleEnvironmentRequest(request, peer);
            Check(host.pendingHostEnvironmentCount == 0 && hostFace.NativeCalls == 1, "host-complete-transaction-dedup");
            int id = EnvironmentId(DemonFaceWaterWire.EnvironmentKind, hostFace);
            host.HandleEnvironmentRequest(DemonFaceWaterWire.Build(Event(id, 2, true), ProtocolRevision), peer);
            host.TickHostEnvironmentRequests();
            Check(hostFace.NativeCalls == 1 && host.sent.Last()[6] == EnvironmentAckTerminal, "host-same-object-new-transaction-terminal");
            if (host.broadcasts.Count == 0) return;
            byte[] state = host.broadcasts[0];
            Check(DemonFaceWaterWire.Valid(state, ProtocolRevision), "host-real-environment-publisher-wire");
            Activate(client); client.HandleDemonFaceWaterState(DemonFaceWaterWire.Read(state));
            Check(clientFace.Drunk && clientFace.NativeCalls == 0 && clientFace.Rewards == 0, "downlink-immediate-bit-no-reward");
            Check(client.pendingEnvironmentRequests.Count == 0, "downlink-clears-matching-request");
            client.HandleDemonFaceWaterState(DemonFaceWaterWire.Read(state)); clientFace.HandleTrigger(32, false);
            Check(client.sent.Count == 1 && clientFace.NativeCalls == 0, "downlink-repeat-no-new-request-or-roll");
            Activate(host); host.environmentStates.Clear(); host.TickDemonFaceWater();
            Check(hostFace.NativeCalls == 1 && host.environmentStates.Count == 1 && host.broadcasts.Count == 2,
                "same-dungeon-network-reset-keeps-native-once");
        }
        private static void LifecycleCases()
        {
            EtgMultiplayerPlugin host = World(false); DemonFaceController face = Face();
            int id = EnvironmentId(DemonFaceWaterWire.EnvironmentKind, face);
            face.HandleTrigger(0, false); face.HandleTrigger(32, true);
            Check(face.NativeCalls == 0 && face.PlayerEntries == 1, "native-nonwater-player-bypass");
            face.HandleTrigger(32, false); face.HandleTrigger(32, false);
            Check(face.Drunk && host.manager.Dungeon.PendingRewards == 1 && host.broadcasts.Count == 1, "host-local-original-once");
            host.manager.Dungeon = new Dungeon();
            Check(host.ApplyDemonFaceWaterRequest(Event(id, 3, true)) == EnvironmentAckUnknown, "old-dungeon-binding-not-applied");
            host.TickDemonFaceWater(); Check(demonFaceWaterBindings.Count == 0, "old-dungeon-binding-pruned");
            EtgMultiplayerPlugin client = World(true);
            client.HandleDemonFaceWaterState(Event(id, 1, false));
            face = Face(); client.TickDemonFaceWater();
            Check(face.Drunk && face.NativeCalls == 0, "downlink-before-binding-applied-later");
            EtgMultiplayerPlugin early = World(false); early.sessionStarted = false; face = Face();
            early.sessionStarted = true;
            Check(early.ApplyDemonFaceWaterRequest(Event(EnvironmentId(DemonFaceWaterWire.EnvironmentKind, face), 1, true)) == EnvironmentAckApplied
                && face.NativeCalls == 1, "start-before-network-binding-kept");
            EtgMultiplayerPlugin beam = World(true); face = Face(); face.HandleBeam(32);
            Check(face.NativeCalls == 1 && beam.sent.Count == 0, "beam-explicitly-unmodified-not-covered");
            EtgMultiplayerPlugin offline = World(false); offline.sessionStarted = false; face = Face(); face.HandleTrigger(32, false);
            Check(face.NativeCalls == 1 && offline.broadcasts.Count == 0, "offline-original-preserved");
            client = World(true); face = Face(); client.environmentSendTokens = 0f;
            face.HandleTrigger(32, false); face.HandleTrigger(32, false);
            Check(client.pendingEnvironmentSends.Count == 1 && client.sent.Count == 0, "pacer-queued-object-dedup");
            Time.unscaledTime += 0.1f; client.TickEnvironmentSends();
            Check(client.pendingEnvironmentSends.Count == 0 && client.sent.Count == 1 && client.pendingEnvironmentRequests.Count == 1,
                "pacer-actual-drain-registers");
            host = World(false); face = Face(); Peer peer = new Peer();
            byte[] request = DemonFaceWaterWire.Build(Event(EnvironmentId(DemonFaceWaterWire.EnvironmentKind, face), 1, true), ProtocolRevision);
            host.HandleEnvironmentRequest(request, peer); host.hostFloorCounter++; host.TickHostEnvironmentRequests();
            Check(face.NativeCalls == 0 && peer.environmentLedger.StatusOf(1) == EnvironmentAckUnknown
                && host.sent.Last()[6] == EnvironmentAckUnknown, "queued-old-floor-rejected-and-ledger-updated");
            host.HandleEnvironmentRequest(request, peer);
            Check(host.pendingHostEnvironmentCount == 0, "queued-old-floor-duplicate-not-readmitted");
        }
        private static void NativeFacts(string assemblyPath, string sourceDirectory)
        {
            using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(assemblyPath))
            {
                TypeDefinition face = native.MainModule.Types.Single(type => type.FullName == "DemonFaceController");
                MethodDefinition hit = face.Methods.Single(method => method.Name == "HitWithWater");
                foreach (string name in new[] { "HandleTrigger", "HandleBeam" })
                {
                    MethodDefinition entry = face.Methods.Single(method => method.Name == name);
                    Check(entry.Body.Instructions.Count(instruction => instruction.Operand is MethodReference
                        && ((MethodReference)instruction.Operand).FullName == hit.FullName) == 1, "cecil-native-water-call-" + name);
                }
                int write = hit.Body.Instructions.ToList().FindIndex(instruction => instruction.OpCode.Code == Code.Stfld
                    && ((FieldReference)instruction.Operand).Name == "m_hasDrunkDeeplyFromTheSweetSweetWaters");
                int start = hit.Body.Instructions.ToList().FindIndex(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).Name == "StartCoroutine");
                Check(write >= 0 && start > write, "cecil-native-drunk-before-coroutine-not-reward-completion");
                TypeDefinition reward = face.NestedTypes.Single(type => type.Name.Contains("ProvideDumbReward"));
                MethodDefinition move = reward.Methods.Single(method => method.Name == "MoveNext");
                Check(move.Body.Instructions.Any(instruction => instruction.OpCode.Code == Code.Ldc_R4 && (float)instruction.Operand == 0.5f)
                    && move.Body.Instructions.Any(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).DeclaringType.FullName == "UnityEngine.WaitForSeconds"), "cecil-native-half-second-wait");
                Check(move.Body.Instructions.Count(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).Name == "GetSingleItemForPlayer") == 1
                    && move.Body.Instructions.Count(instruction => instruction.Operand is MethodReference
                    && ((MethodReference)instruction.Operand).Name == "SpawnItem") == 1, "cecil-native-table-and-spawn-once");
            }
            string environment = File.ReadAllText(Path.Combine(sourceDirectory, "EtgMultiplayerEnvironment.cs"));
            string mod = File.ReadAllText(Path.Combine(sourceDirectory, "EtgMultiplayerMod.cs"));
            Check(environment.Contains("InstallDemonFaceWaterHooks(harmony);")
                && environment.Contains("HandleDemonFaceWaterState(DemonFaceWaterWire.Read(packet));")
                && environment.Replace("\r\n", "\n").Contains("environmentSnapshotTimer = 0.75f;\n            TickTorches();\n            TickDemonFaceWater();"),
                "source-static-installer-downlink-tick");
            Check(mod.Contains("data[25] != DemonFaceWaterWire.EnvironmentKind || DemonFaceWaterWire.Valid(data, ProtocolRevision)"),
                "source-static-shape-boundary");
            Check(environment.Contains("(state.terminalTrigger && state.lastStatus == EnvironmentTriggered)")
                && environment.Contains("PublishEnvironmentState(state, state.lastStatus);"), "source-static-terminal-republish");
            string clear = environment.Substring(environment.IndexOf("private void ClearEnvironmentState()", StringComparison.Ordinal));
            Check(clear.Contains("environmentStates.Clear();") && clear.Contains("pendingEnvironmentRequests.Clear();")
                && clear.Contains("pendingHostEnvironmentRequests.Clear();") && clear.Contains("environmentLedger.Clear();")
                && clear.Contains("pendingEnvironmentSends.Clear();"), "source-static-existing-network-reset");
        }
        public static int Main(string[] args)
        {
            int unexpected = 0;
            try
            {
                EtgMultiplayerPlugin installer = new EtgMultiplayerPlugin();
                Harmony harmony = new Harmony("etgm.tests.demon-face-water");
                installer.InstallDemonFaceWaterHooks(harmony);
                Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(DemonFaceController), "HandleTrigger")).Transpilers.Count == 1,
                    "actual-installer-patches-trigger");
                WireCases(); FamilyIsolationCases(); SharedRewardCases(); LifecycleCases(); NativeFacts(args[0], args[1]);
            }
            catch (Exception error) { unexpected++; Console.WriteLine("UNEXPECTED " + error); }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " unexpected=" + unexpected
                + " nativeUnityExecution=false cecilReadOnly=true");
            return failures == 0 && unexpected == 0 ? 0 : 1;
        }
    }
}
