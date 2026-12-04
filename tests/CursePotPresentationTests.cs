using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }

    public sealed class Transform { public Vector3 position; }

    public class Component
    {
        private static int nextInstance;
        private readonly int instanceId = ++nextInstance;
        public Transform transform = new Transform();
        public int GetInstanceID() { return instanceId; }
        public T GetComponent<T>() where T : class { return this as T; }
    }

    public static class Time { public static float unscaledTime; }

    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Min(float left, float right) { return Math.Min(left, right); }
    }
}

namespace Dungeonator
{
    public sealed class RoomArea { public IntVector2 basePosition; }
    public sealed class RoomHandler { public readonly RoomArea area = new RoomArea(); }
}

public struct IntVector2
{
    public int x, y;
    public static IntVector2 Zero { get { return new IntVector2(); } }
}

public static class ModeledRoomLookup
{
    public static Dungeonator.RoomHandler GetAbsoluteRoom(this Vector3 position) { return null; }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }

        public static MethodInfo Method(Type type, string name, Type[] arguments = null)
        {
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            return arguments == null ? type.GetMethod(name, flags) : type.GetMethod(name, flags, null, arguments, null);
        }
    }

    public sealed class HarmonyMethod
    {
        public readonly MethodInfo method;
        public HarmonyMethod(MethodInfo value) { method = value; }
    }

    public sealed class ModeledPatch
    {
        public HarmonyMethod prefix, postfix;
    }

    public sealed class Harmony
    {
        public readonly Dictionary<MethodBase, ModeledPatch> patches = new Dictionary<MethodBase, ModeledPatch>();
        public void Patch(MethodBase original, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        {
            patches[original] = new ModeledPatch { prefix = prefix, postfix = postfix };
        }
    }
}

public sealed class PlayerController
{
    public int ModeledOwnerSlot;
    public int ModeledCurseApplications;
}

public sealed class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}

public sealed class tk2dSpriteAnimationClip
{
    public string name;
}

public sealed class tk2dSpriteAnimator
{
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame;
    public int ModeledExcitedStarts, ModeledIdleStarts;
    private float modeledClipTime;

    public bool IsPlaying(string name) { return CurrentClip != null && CurrentClip.name == name; }

    public void Play(string name)
    {
        CurrentClip = new tk2dSpriteAnimationClip { name = name };
        CurrentFrame = 0;
        modeledClipTime = 0f;
        if (name == "curse_pot_curse") ModeledExcitedStarts++;
        if (name == "curse_pot_idle") ModeledIdleStarts++;
    }

    public void ModeledAdvance(float deltaTime)
    {
        if (CurrentClip == null) return;
        modeledClipTime += deltaTime;
        float frameRate = CurrentClip.name == "curse_pot_curse" ? 8f : 6f;
        int frameCount = CurrentClip.name == "curse_pot_curse" ? 6 : 4;
        CurrentFrame = (int)(modeledClipTime * frameRate) % frameCount;
    }
}

public sealed class MinorBreakable : Component
{
    public bool IsBroken;
    public bool ModeledBreakSucceeds = true;
    public int ModeledBreakCalls;
    public void Break() { ModeledBreakCalls++; if (ModeledBreakSucceeds) IsBroken = true; }
    public void Break(Vector2 direction) { Break(); }
}

public sealed class MajorBreakable : Component { public bool IsDestroyed; }
public sealed class FlippableCover : Component { }
public sealed class Chest : Component { public string overrideOpenAnimName; }

public sealed class CursePotController : Component
{
    private readonly List<PlayerController> m_cursedPlayers = new List<PlayerController>();
    public readonly MinorBreakable minorBreakable = new MinorBreakable();
    public readonly tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public string IdleAnim = "curse_pot_idle";
    public string AnimToPlayWhenExcited = "curse_pot_curse";
    public float TimeToCursePoint = 1.5f;
    public int ModeledNativeUpdateCalls, ModeledDoCurseCalls;
    public float ModeledDeltaTime;
    private float modeledCurseTimer;
    public List<PlayerController> ModeledLocalPlayers { get { return m_cursedPlayers; } }

    public void Update()
    {
        ModeledNativeUpdateCalls++;
        if (minorBreakable.IsBroken) return;
        if (m_cursedPlayers.Count == 0)
        {
            if (!spriteAnimator.IsPlaying(IdleAnim)) spriteAnimator.Play(IdleAnim);
            modeledCurseTimer = 0f;
            return;
        }
        if (!spriteAnimator.IsPlaying(AnimToPlayWhenExcited)) spriteAnimator.Play(AnimToPlayWhenExcited);
        modeledCurseTimer += ModeledDeltaTime;
        if (modeledCurseTimer < TimeToCursePoint) return;
        foreach (PlayerController player in m_cursedPlayers) DoCurse(player);
        modeledCurseTimer = 0f;
    }

    public void DoCurse(PlayerController player)
    {
        ModeledDoCurseCalls++;
        player.ModeledCurseApplications++;
    }
}

namespace EtgMultiplayer
{
    public sealed class FloorDescriptor { public bool ModeledReady = true; }

    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int ModeledSlot;
        public PeerHandle(int slot) { ModeledSlot = slot; }
        public bool IsValid { get { return ModeledSlot >= 0; } }
        public bool Equals(PeerHandle other) { return ModeledSlot == other.ModeledSlot; }
        public override bool Equals(object value) { return value is PeerHandle && Equals((PeerHandle)value); }
        public override int GetHashCode() { return ModeledSlot; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static class NpcBlocknerWire
        {
            public const byte EnvironmentKind = 17;
            public static bool Valid(byte[] packet, byte revision)
            { throw new NotSupportedException("Blockner validation is outside the curse-pot fixture."); }
        }
        private void HandleNpcBlocknerState(byte[] packet)
        { throw new NotSupportedException("Blockner state is outside the curse-pot fixture."); }
        private void TickNpcBlockner() { }
        private sealed class NpcPersonalVariant { public int source; }
        private static bool IsNpcPersonalReward(Component component) { return false; }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private static bool ValidNpcPersonalVariantPacket(byte[] packet)
        { throw new NotSupportedException("Personal NPC admission is outside the curse-pot fixture."); }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection)
        { throw new NotSupportedException("Personal NPC request is outside the curse-pot fixture."); }
        private void CompleteNpcPersonalVariant(uint request, byte outcome)
        { throw new NotSupportedException("Personal NPC acknowledgement is outside the curse-pot fixture."); }
        private static EtgMultiplayerPlugin Instance;
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot;
            public float lastRx;
            public bool recoveryRequired;
            public readonly EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }

        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private bool HasManualPeer, hosting, generationAssemblyOpen, replayingEnvironment, modeledLoading;
        private bool sessionStarted = true;
        private bool TransportReady = true;
        private byte mySlot;
        private PeerHandle manualPeer;
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor();
        private ModelNetwork modeledNetwork;
        private readonly Harmony modeledHooks = new Harmony();
        private CursePotController modeledPot;
        private int modeledKickableBreakCalls;
        private bool modeledLastOriginalRan;
        private static int checks, failures;
        private const int ModeledMinorId = 465013;
        private const byte ExpectedCurseKind = 13;

        private bool IsHostOrClientLoading() { return modeledLoading; }
        private static bool NativeFloorReady(FloorDescriptor floor) { return floor.ModeledReady; }
        private static int KickableEnvironmentId(Component component) { return 0; }
        private static int TableId(FlippableCover cover) { return 0; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void InstallMirrorShatterHooks(Harmony harmony) { }
        private void InstallTruthChestHooks(Harmony harmony) { }
        private void InstallFireplaceHooks(Harmony harmony) { }
        private void InstallKickableHooks(Harmony harmony) { }
        private void InstallCrestStateHooks(Harmony harmony) { }
        // Unrelated family installers are outside this fixture; actual wire validators are compiled.
        private void InstallTorchHooks(Harmony harmony) { }
        private void InstallDemonFaceWaterHooks(Harmony harmony) { }
        private void HandleDemonFaceWaterState(DemonFaceWaterEvent value)
        { throw new NotSupportedException("DemonFace water state is not tested by this fixture"); }
        private bool IsChestCarrySourceTerminal(int id)
        { throw new NotSupportedException("Chest carry state is not tested by this fixture"); }
        private void LogBoth(string message) { }
        private void EnvironmentLogThrottled(string category, string message) { }
        private void CaptureKickableBreak(MinorBreakable minor) { modeledKickableBreakCalls++; }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { modeledNetwork.Send(this, target, packet); }
        private void SettleChestKey(uint txn, byte status) { }
        private bool HasChestKeyEscrow(uint txn) { return false; }
        private bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        private void BroadcastWorldPacket(byte[] packet)
        {
            foreach (Peer peer in peers.Values) modeledNetwork.Send(this, peer.handle, packet);
        }

        private sealed class ModeledDatagram
        {
            public EtgMultiplayerPlugin source;
            public PeerHandle target;
            public byte[] packet;
        }

        private sealed class ModelNetwork
        {
            public readonly EtgMultiplayerPlugin[] endpoints = new EtgMultiplayerPlugin[4];
            public readonly List<ModeledDatagram> sent = new List<ModeledDatagram>();
            private readonly Queue<ModeledDatagram> pending = new Queue<ModeledDatagram>();
            private readonly Guid session = new Guid("00000465-0000-4000-8000-000000000001");

            public ModelNetwork()
            {
                Time.unscaledTime = 10f;
                for (int slot = 0; slot < endpoints.Length; slot++)
                {
                    EtgMultiplayerPlugin endpoint = new EtgMultiplayerPlugin();
                    endpoints[slot] = endpoint;
                    endpoint.mySlot = (byte)slot;
                    endpoint.HasManualPeer = slot != 0;
                    endpoint.hosting = slot == 0;
                    endpoint.manualPeer = new PeerHandle(0);
                    endpoint.modeledNetwork = this;
                    endpoint.modeledPot = AddPot(endpoint, ModeledMinorId, 4f, 6f);
                    endpoint.InstallEnvironmentHooks(endpoint.modeledHooks);
                }
                for (int slot = 1; slot < endpoints.Length; slot++)
                {
                    Peer peer = new Peer { handle = new PeerHandle(slot), assignedSlot = slot };
                    endpoints[0].peers.Add(peer.handle, peer);
                }
            }

            public CursePotController AddPot(EtgMultiplayerPlugin endpoint, int id, float horizontal, float vertical)
            {
                CursePotController pot = new CursePotController();
                pot.transform.position = pot.minorBreakable.transform.position = new Vector3(horizontal, vertical, 0f);
                endpoint.environmentFrozenIdByInstance.Add(pot.minorBreakable.GetInstanceID(),
                    new FrozenEnvironmentId { id = id, kind = EnvironmentMinor });
                endpoint.environmentIndex.Add(id, pot.minorBreakable);
                return pot;
            }

            public void Send(EtgMultiplayerPlugin source, PeerHandle target, byte[] packet)
            {
                ModeledDatagram datagram = new ModeledDatagram { source = source, target = target, packet = (byte[])packet.Clone() };
                sent.Add(datagram);
                pending.Enqueue(datagram);
            }

            public bool Deliver(EtgMultiplayerPlugin source, EtgMultiplayerPlugin target, byte[] packet)
            {
                byte[] envelopeBytes = EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 1, 1,
                    session, (uint)(source.mySlot + 1));
                WireEnvelope envelope;
                string error;
                if (!EnvelopeCodec.TryRead(envelopeBytes, envelopeBytes.Length, out envelope, out error)) return false;
                byte[] payload = new byte[envelope.InnerLength];
                Array.Copy(envelopeBytes, envelope.InnerOffset, payload, 0, payload.Length);
                if (!ModelAdmitEnvironmentPacket(payload)) return false;
                Instance = target;
                if (target.IsClient) target.ModelClientDispatchSourceSlice(payload);
                else target.ModelHostDispatchSourceSlice(payload, target.peers[new PeerHandle(source.mySlot)]);
                return true;
            }

            public void Pump()
            {
                while (pending.Count != 0)
                {
                    ModeledDatagram datagram = pending.Dequeue();
                    Deliver(datagram.source, endpoints[datagram.target.ModeledSlot], datagram.packet);
                }
            }

            public void Step(EtgMultiplayerPlugin endpoint, CursePotController pot, float deltaTime)
            {
                Instance = endpoint;
                Time.unscaledTime += deltaTime;
                pot.ModeledDeltaTime = deltaTime;
                ModeledPatch patch;
                bool original = true;
                if (endpoint.modeledHooks.patches.TryGetValue(AccessTools.Method(typeof(CursePotController), "Update"), out patch)
                    && patch.prefix != null) original = (bool)patch.prefix.method.Invoke(null, new object[] { pot });
                endpoint.modeledLastOriginalRan = original;
                if (original) pot.Update();
                if (patch != null && patch.postfix != null) patch.postfix.method.Invoke(null, new object[] { pot });
                pot.spriteAnimator.ModeledAdvance(deltaTime);
            }

            public void Frames(EtgMultiplayerPlugin endpoint, int count)
            {
                for (int frame = 0; frame < count; frame++)
                {
                    Step(endpoint, endpoint.modeledPot, 0.02f);
                    Pump();
                }
            }

            public void Break(EtgMultiplayerPlugin endpoint, MinorBreakable minor, bool direction)
            {
                Instance = endpoint;
                MethodInfo method = AccessTools.Method(typeof(MinorBreakable), "Break", direction ? new Type[] { typeof(Vector2) } : Type.EmptyTypes);
                ModeledPatch patch;
                bool original = true;
                if (endpoint.modeledHooks.patches.TryGetValue(method, out patch) && patch.prefix != null)
                    original = (bool)patch.prefix.method.Invoke(null, new object[] { minor });
                if (original)
                {
                    if (direction) minor.Break(new Vector2(1f, 0f));
                    else minor.Break();
                }
                if (patch != null && patch.postfix != null) patch.postfix.method.Invoke(null, new object[] { minor });
            }

            public ModeledDatagram LastPacket(int sourceSlot, byte message, byte kind)
            {
                for (int index = sent.Count - 1; index >= 0; index--)
                {
                    ModeledDatagram datagram = sent[index];
                    if (datagram.source.mySlot == sourceSlot && datagram.packet[4] == message
                        && (message == MsgEnvironmentAck || datagram.packet[25] == kind)) return datagram;
                }
                return null;
            }
        }

        private static object ReadCurseState(EtgMultiplayerPlugin endpoint, int id)
        {
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "cursePotStates");
            return field == null ? null : ((IDictionary)field.GetValue(endpoint))[id];
        }

        private static byte ReadCurseMask(EtgMultiplayerPlugin endpoint, int id)
        {
            object state = ReadCurseState(endpoint, id);
            return state == null ? (byte)0 : (byte)AccessTools.Field(state.GetType(), "occupiedSlots").GetValue(state);
        }

        private static uint ReadCurseRevision(EtgMultiplayerPlugin endpoint, int id)
        {
            object state = ReadCurseState(endpoint, id);
            if (state == null) return 0;
            EnvironmentState wire = (EnvironmentState)AccessTools.Field(state.GetType(), "wire").GetValue(state);
            return wire.revision;
        }

        private static TransactionLedger ReadReportLedger(EtgMultiplayerPlugin endpoint, Peer peer)
        {
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "cursePotReportLedgers");
            return field == null ? null : (TransactionLedger)((IDictionary)field.GetValue(endpoint))[peer];
        }

        private static int PendingReports(EtgMultiplayerPlugin endpoint, int id)
        {
            int count = 0;
            foreach (ClientEnvironmentRequest request in endpoint.pendingEnvironmentRequests.Values)
                if (request.id == id && request.packet[25] == ExpectedCurseKind) count++;
            return count;
        }

        private static int QueuedReports(EtgMultiplayerPlugin endpoint, int id)
        {
            int count = 0;
            foreach (byte[] packet in endpoint.pendingEnvironmentSends)
                if (packet[25] == ExpectedCurseKind && BitConverter.ToInt32(packet, 8) == id) count++;
            return count;
        }

        private static void Check(bool passed, string name)
        {
            checks++;
            if (!passed) failures++;
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
        }

        private static void Run(string name, Action body)
        {
            try { body(); }
            catch (Exception error)
            {
                checks++;
                failures++;
                Exception detail = error is TargetInvocationException && error.InnerException != null ? error.InnerException : error;
                Console.WriteLine("FAIL " + name + " exception=" + detail.GetType().Name + " " + detail.Message);
            }
        }

        private static void SourceRegistration()
        {
            MethodInfo prefix = typeof(EtgMultiplayerPlugin).GetMethod("CursePotUpdatePrefix", BindingFlags.Public | BindingFlags.Static);
            MethodInfo postfix = typeof(EtgMultiplayerPlugin).GetMethod("CursePotUpdatePostfix", BindingFlags.Public | BindingFlags.Static);
            Console.WriteLine("SOURCE_METHOD CursePotUpdatePrefix=" + (prefix == null ? "ABSENT" : "PRESENT"));
            Console.WriteLine("SOURCE_METHOD CursePotUpdatePostfix=" + (postfix == null ? "ABSENT" : "PRESENT"));
            Check(prefix != null && prefix.ReturnType == typeof(bool), "source.public-prefix-present");
            Check(postfix != null && postfix.ReturnType == typeof(void), "source.public-postfix-present");
            Check(PluginVersion == "0." + WireProtocol.CompatibilityRevision + ".0" && WireProtocol.Revision >= 240,
                "source.version-matches-integrated-protocol");
            FieldInfo kind = AccessTools.Field(typeof(EtgMultiplayerPlugin), "EnvironmentCursePot");
            Check(kind != null && (byte)kind.GetRawConstantValue() == ExpectedCurseKind, "source.kind13-constant");
            ModelNetwork network = new ModelNetwork();
            EtgMultiplayerPlugin host = network.endpoints[0];
            ModeledPatch updatePatch;
            bool installed = host.modeledHooks.patches.TryGetValue(AccessTools.Method(typeof(CursePotController), "Update"), out updatePatch);
            Check(installed && updatePatch.prefix != null && updatePatch.prefix.method == prefix
                && updatePatch.postfix != null && updatePatch.postfix.method == postfix, "source.real-update-prefix-postfix-registration");
            foreach (Type[] signature in new Type[][] { Type.EmptyTypes, new Type[] { typeof(Vector2) } })
            {
                ModeledPatch minorPatch;
                bool hooked = host.modeledHooks.patches.TryGetValue(AccessTools.Method(typeof(MinorBreakable), "Break", signature), out minorPatch);
                Check(hooked && minorPatch.prefix.method.Name == "MinorBreakPrefix" && minorPatch.postfix.method.Name == "MinorBreakPostfix",
                    "source.existing-minor-break-registration-" + signature.Length);
            }
        }

        private static void HostOwnerPresentation()
        {
            ModelNetwork network = new ModelNetwork();
            EtgMultiplayerPlugin host = network.endpoints[0], observer = network.endpoints[1];
            PlayerController owner = new PlayerController { ModeledOwnerSlot = 0 };
            host.modeledPot.ModeledLocalPlayers.Add(owner);
            network.Step(host, host.modeledPot, 0.02f);
            Check(ReadCurseMask(host, ModeledMinorId) == 1, "host.native-list-samples-mask1");
            ModeledDatagram report = network.LastPacket(0, MsgEnvironmentState, ExpectedCurseKind);
            Check(report != null && report.packet.Length == 40 && BitConverter.ToUInt32(report.packet, 0) == WireProtocol.Magic
                && report.packet[7] == WireProtocol.Revision && report.packet[26] == 1, "host.real-publish-kind13-header-mask1");
            Check(report != null && BitConverter.ToInt32(report.packet, 8) == ModeledMinorId,
                "host.kind13-binds-existing-frozen-minor-id");
            network.Pump();
            Check(ReadCurseMask(observer, ModeledMinorId) == 1, "client.normal-dispatch-reaches-kind13-state-handler");
            network.Frames(observer, 120);
            Check(observer.modeledPot.spriteAnimator.IsPlaying("curse_pot_curse"), "client.remote-only-excited");
            Check(observer.modeledPot.spriteAnimator.ModeledExcitedStarts == 1 && observer.modeledPot.spriteAnimator.CurrentFrame > 0,
                "client.remote-only-consecutive-frames-do-not-restart");
            Check(observer.modeledPot.ModeledNativeUpdateCalls == 0 && observer.modeledPot.ModeledDoCurseCalls == 0
                && observer.modeledPot.ModeledLocalPlayers.Count == 0, "client.remote-only-never-enters-modeled-do-curse");
            network.Frames(host, 100);
            Check(host.modeledPot.ModeledNativeUpdateCalls == 101 && owner.ModeledCurseApplications > 0,
                "host.local-list-retains-modeled-native-update-and-do-curse");
        }

        private static void ColdInactivePots()
        {
            ModelNetwork network = new ModelNetwork();
            foreach (EtgMultiplayerPlugin endpoint in network.endpoints)
            {
                network.Step(endpoint, endpoint.modeledPot, 0.02f);
                network.Pump();
                Check(endpoint.modeledLastOriginalRan && endpoint.modeledPot.spriteAnimator.IsPlaying("curse_pot_idle"),
                    "cold.inactive-pot-retains-modeled-native-idle-slot" + endpoint.mySlot);
            }
            Time.unscaledTime += 0.8f;
            foreach (EtgMultiplayerPlugin endpoint in network.endpoints)
            {
                Instance = endpoint;
                endpoint.TickEnvironment(0.02f);
                network.Step(endpoint, endpoint.modeledPot, 0.02f);
            }
            Check(network.sent.Count == 0, "cold.never-activated-pots-do-not-report-or-republish-inactive-state");
            Check(network.endpoints[1].environmentRequestCounter == 0
                && network.endpoints[1].pendingEnvironmentRequests.Count == 0
                && network.endpoints[1].pendingEnvironmentSends.Count == 0,
                "cold.inactive-client-does-not-consume-report-transactions");
        }

        private static void ClientOwnerAndAck()
        {
            ModelNetwork network = new ModelNetwork();
            EtgMultiplayerPlugin host = network.endpoints[0], client = network.endpoints[1], observer = network.endpoints[2];
            PlayerController owner = new PlayerController { ModeledOwnerSlot = 1 };
            client.modeledPot.ModeledLocalPlayers.Add(owner);
            network.Step(client, client.modeledPot, 0.02f);
            ModeledDatagram request = network.LastPacket(1, MsgEnvironmentState, ExpectedCurseKind);
            Check(request != null && request.packet[5] == 1 && request.packet[24] == EnvironmentTrapRequest
                && request.packet[26] == 1 && BitConverter.ToSingle(request.packet, 28) == 0f,
                "client.actual-local-list-reports-kind13-occupied1");
            Check(request != null && BitConverter.ToInt32(request.packet, 8) == ModeledMinorId
                && PendingReports(client, ModeledMinorId) == 1, "client.report-uses-real-dispatch-and-pending-transaction");
            network.Pump();
            Check(ReadCurseMask(host, ModeledMinorId) == 2 && ReadCurseMask(observer, ModeledMinorId) == 2,
                "host.real-request-dispatch-unions-client-owner-and-relays");
            ModeledDatagram ack = network.LastPacket(0, MsgEnvironmentAck, 0);
            Check(ack != null && ack.packet[6] == EnvironmentAckApplied && request != null
                && BitConverter.ToUInt32(ack.packet, 8) == BitConverter.ToUInt32(request.packet, 12)
                && BitConverter.ToInt32(ack.packet, 12) == ModeledMinorId && PendingReports(client, ModeledMinorId) == 0,
                "client.real-environment-ack-clears-exact-report");
            TransactionLedger reportLedger = ReadReportLedger(host, host.peers[new PeerHandle(1)]);
            Check(reportLedger != null && reportLedger.Count == 1 && host.peers[new PeerHandle(1)].environmentLedger.Count == 0,
                "host.real-dedicated-report-ledger-admits-without-advancing-old-ledger");
            network.Frames(host, 100);
            network.Frames(observer, 100);
            Check(host.modeledPot.spriteAnimator.IsPlaying("curse_pot_curse")
                && observer.modeledPot.spriteAnimator.IsPlaying("curse_pot_curse"), "client-owner-host-and-another-client-excited");
            Check(host.modeledPot.ModeledDoCurseCalls == 0 && observer.modeledPot.ModeledDoCurseCalls == 0
                && owner.ModeledCurseApplications == 0, "client-owner-observers-do-not-call-owner-modeled-do-curse");
        }

        private static void MultipleOwnersAndOwnEcho()
        {
            ModelNetwork network = new ModelNetwork();
            for (int slot = 0; slot <= 2; slot++)
            {
                EtgMultiplayerPlugin endpoint = network.endpoints[slot];
                endpoint.modeledPot.ModeledLocalPlayers.Add(new PlayerController { ModeledOwnerSlot = slot });
                network.Step(endpoint, endpoint.modeledPot, 0.02f);
                network.Pump();
            }
            Check(ReadCurseMask(network.endpoints[0], ModeledMinorId) == 7, "owners.host-and-two-clients-OR-mask7");
            network.endpoints[0].modeledPot.ModeledLocalPlayers.Clear();
            network.Step(network.endpoints[0], network.endpoints[0].modeledPot, 0.02f);
            network.Pump();
            Check(ReadCurseMask(network.endpoints[0], ModeledMinorId) == 6, "owners.host-exit-keeps-two-remote-owners");
            network.endpoints[1].modeledPot.ModeledLocalPlayers.Clear();
            network.Step(network.endpoints[1], network.endpoints[1].modeledPot, 0.02f);
            network.Pump();
            Check(ReadCurseMask(network.endpoints[0], ModeledMinorId) == 4, "owners.first-client-exit-keeps-last-owner");
            EtgMultiplayerPlugin last = network.endpoints[2];
            last.modeledPot.ModeledLocalPlayers.Clear();
            network.Step(last, last.modeledPot, 0.02f);
            Check(last.modeledLastOriginalRan && last.modeledPot.spriteAnimator.IsPlaying("curse_pot_idle"),
                "owners.own-old-echo-does-not-force-excited-after-local-exit");
            network.Pump();
            network.Step(network.endpoints[3], network.endpoints[3].modeledPot, 0.02f);
            Check(ReadCurseMask(network.endpoints[0], ModeledMinorId) == 0
                && ReadCurseMask(network.endpoints[3], ModeledMinorId) == 0
                && network.endpoints[3].modeledPot.spriteAnimator.IsPlaying("curse_pot_idle"), "owners.last-exit-converges-idle");
        }

        private static void LocalListAndReadiness()
        {
            ModelNetwork network = new ModelNetwork();
            EtgMultiplayerPlugin host = network.endpoints[0], client = network.endpoints[1];
            host.modeledPot.ModeledLocalPlayers.Add(new PlayerController { ModeledOwnerSlot = 0 });
            network.Step(host, host.modeledPot, 0.02f);
            network.Pump();
            PlayerController local = new PlayerController { ModeledOwnerSlot = 1 };
            List<PlayerController> originalList = client.modeledPot.ModeledLocalPlayers;
            originalList.Add(local);
            network.Frames(client, 100);
            Check(client.modeledPot.ModeledNativeUpdateCalls == 100 && local.ModeledCurseApplications > 0,
                "prefix.local-nonempty-list-yields-to-modeled-native-do-curse");
            Check(ReferenceEquals(originalList, client.modeledPot.ModeledLocalPlayers)
                && originalList.Count == 1 && ReferenceEquals(originalList[0], local), "prefix.samples-but-never-writes-native-list");
            originalList.Clear();
            int calls = client.modeledPot.ModeledNativeUpdateCalls;
            int reports = network.sent.Count;
            client.sessionStarted = false;
            network.Step(client, client.modeledPot, 0.02f);
            Check(client.modeledLastOriginalRan && client.modeledPot.ModeledNativeUpdateCalls == calls + 1
                && client.modeledPot.spriteAnimator.IsPlaying("curse_pot_idle") && network.sent.Count == reports,
                "prefix.offline-preserves-modeled-native-path-and-no-report");
            client.sessionStarted = true;
            client.generationAssemblyOpen = true;
            network.Step(client, client.modeledPot, 0.02f);
            Check(client.modeledLastOriginalRan && client.modeledPot.spriteAnimator.IsPlaying("curse_pot_idle")
                && network.sent.Count == reports, "prefix.unready-generation-preserves-modeled-native-path");
            client.generationAssemblyOpen = false;
            client.modeledLoading = true;
            network.Step(client, client.modeledPot, 0.02f);
            Check(client.modeledLastOriginalRan && network.sent.Count == reports, "prefix.unready-loading-preserves-modeled-native-path");
            client.modeledLoading = false;
            client.currentFloorDescriptor.ModeledReady = false;
            network.Step(client, client.modeledPot, 0.02f);
            Check(client.modeledLastOriginalRan && network.sent.Count == reports, "prefix.unready-native-floor-preserves-modeled-native-path");
            client.currentFloorDescriptor.ModeledReady = true;
            client.modeledPot.minorBreakable.IsBroken = true;
            network.Step(client, client.modeledPot, 0.02f);
            Check(client.modeledLastOriginalRan && network.sent.Count == reports, "prefix.broken-pot-preserves-modeled-native-path");
        }

        private static void TransactionsAndPeriodicReports()
        {
            ModelNetwork network = new ModelNetwork();
            EtgMultiplayerPlugin host = network.endpoints[0], client = network.endpoints[1];
            client.modeledPot.ModeledLocalPlayers.Add(new PlayerController { ModeledOwnerSlot = 1 });
            network.Step(client, client.modeledPot, 0.02f);
            ModeledDatagram first = network.LastPacket(1, MsgEnvironmentState, ExpectedCurseKind);
            network.Pump();
            uint revision = ReadCurseRevision(host, ModeledMinorId);
            if (first != null) network.Deliver(client, host, first.packet);
            network.Pump();
            TransactionLedger reportLedger = ReadReportLedger(host, host.peers[new PeerHandle(1)]);
            ModeledDatagram duplicateAck = network.LastPacket(0, MsgEnvironmentAck, 0);
            Check(first != null && revision != 0 && ReadCurseRevision(host, ModeledMinorId) == revision
                && reportLedger != null && reportLedger.Count == 1 && duplicateAck != null
                && duplicateAck.packet[6] == EnvironmentAckApplied
                && BitConverter.ToUInt32(duplicateAck.packet, 8) == BitConverter.ToUInt32(first.packet, 12),
                "transactions.duplicate-report-ACKs-without-reapplying");
            ModeledDatagram oldEcho = network.LastPacket(0, MsgEnvironmentState, ExpectedCurseKind);
            Time.unscaledTime += 0.8f;
            network.Step(client, client.modeledPot, 0.02f);
            ModeledDatagram periodic = network.LastPacket(1, MsgEnvironmentState, ExpectedCurseKind);
            Check(first != null && periodic != null
                && BitConverter.ToUInt32(periodic.packet, 12) > BitConverter.ToUInt32(first.packet, 12)
                && periodic.packet[26] == 1, "transactions.client-periodically-reports-current-occupancy");
            network.Pump();
            client.modeledPot.ModeledLocalPlayers.Clear();
            network.Step(client, client.modeledPot, 0.02f);
            network.Pump();
            uint exitedRevision = ReadCurseRevision(host, ModeledMinorId);
            if (first != null) network.Deliver(client, host, first.packet);
            if (oldEcho != null) network.Deliver(host, client, oldEcho.packet);
            network.Pump();
            Check(exitedRevision > revision && ReadCurseMask(host, ModeledMinorId) == 0
                && ReadCurseRevision(host, ModeledMinorId) == exitedRevision, "transactions.old-owner-report-cannot-reenter-after-exit");
            Check(oldEcho != null && ReadCurseMask(client, ModeledMinorId) == 0,
                "transactions.actual-client-recordrevision-rejects-old-echo");
        }

        private static void ReportLedgerIsolation()
        {
            ModelNetwork network = new ModelNetwork();
            EtgMultiplayerPlugin host = network.endpoints[0], client = network.endpoints[1];
            MinorBreakable ordinary = network.AddPot(client, ModeledMinorId + 8, 20f, 6f).minorBreakable;
            network.Break(client, ordinary, false);
            ModeledDatagram delayedBreak = network.LastPacket(1, MsgEnvironmentState, EnvironmentMinor);
            client.modeledPot.ModeledLocalPlayers.Add(new PlayerController { ModeledOwnerSlot = 1 });
            network.Step(client, client.modeledPot, 0.02f);
            ModeledDatagram newerReport = network.LastPacket(1, MsgEnvironmentState, ExpectedCurseKind);
            uint breakTxn = delayedBreak == null ? 0 : BitConverter.ToUInt32(delayedBreak.packet, 12);
            uint reportTxn = newerReport == null ? 0 : BitConverter.ToUInt32(newerReport.packet, 12);
            Check(delayedBreak != null && newerReport != null && breakTxn != 0 && reportTxn == breakTxn + 1
                && client.pendingEnvironmentRequests.ContainsKey(breakTxn), "ledger.real-break-n-precedes-real-kind13-n-plus1-send");
            if (newerReport != null) network.Deliver(client, host, newerReport.packet);
            Peer peer = host.peers[new PeerHandle(1)];
            TransactionLedger reportLedger = ReadReportLedger(host, peer);
            Check(reportLedger != null && reportLedger.Highest == reportTxn && reportLedger.Count == 1
                && ReadCurseMask(host, ModeledMinorId) == 2, "ledger.kind13-n-plus1-admitted-through-real-host-handler");
            Check(peer.environmentLedger.Count == 0 && !peer.environmentLedger.HasHighest,
                "ledger.kind13-n-plus1-does-not-advance-old-environment-ledger");
            Check(newerReport != null && reportLedger != null && breakTxn != 0 && peer.environmentLedger.IsNew(breakTxn),
                "ledger.first-delayed-break-n-remains-IsNew-after-kind13-n-plus1");
            uint revision = ReadCurseRevision(host, ModeledMinorId);
            ModeledDatagram firstAck = network.LastPacket(0, MsgEnvironmentAck, 0);
            if (newerReport != null) network.Deliver(client, host, newerReport.packet);
            ModeledDatagram retryAck = network.LastPacket(0, MsgEnvironmentAck, 0);
            Check(firstAck != null && retryAck != null && !ReferenceEquals(firstAck, retryAck)
                && retryAck.packet[6] == EnvironmentAckApplied && BitConverter.ToUInt32(retryAck.packet, 8) == reportTxn
                && reportLedger != null && reportLedger.Count == 1 && ReadCurseRevision(host, ModeledMinorId) == revision,
                "ledger.dedicated-report-retry-is-deduplicated-and-ACKed");
            Check(newerReport != null && reportLedger != null && peer.environmentLedger.IsNew(breakTxn),
                "ledger.report-retry-still-does-not-stale-the-delayed-break");
        }

        private static void BreakCleanup()
        {
            ModelNetwork network = new ModelNetwork();
            EtgMultiplayerPlugin client = network.endpoints[1];
            client.modeledPot.ModeledLocalPlayers.Add(new PlayerController { ModeledOwnerSlot = 1 });
            network.Step(client, client.modeledPot, 0.02f);
            Time.unscaledTime += 0.8f;
            client.environmentSendTokens = 0f;
            client.environmentSendTokenAt = Time.unscaledTime;
            network.Step(client, client.modeledPot, 0f);
            CursePotController other = network.AddPot(client, ModeledMinorId + 1, 8f, 6f);
            other.ModeledLocalPlayers.Add(new PlayerController { ModeledOwnerSlot = 1 });
            network.Step(client, other, 0f);
            uint ordinaryTxn = ++client.environmentRequestCounter;
            client.DispatchEnvironmentRequest(client.BuildEnvironmentRequestPacket(ModeledMinorId + 2,
                EnvironmentMinor, 100000f, new Vector2(10f, 6f), ordinaryTxn), ModeledMinorId + 2, ordinaryTxn);
            bool registeredWithReports = ReadCurseState(client, ModeledMinorId) != null
                && PendingReports(client, ModeledMinorId) == 1 && QueuedReports(client, ModeledMinorId) == 1;
            Check(registeredWithReports, "break.fixture-has-real-state-sent-and-queued-reports");
            client.replayingEnvironment = true;
            client.modeledPot.minorBreakable.ModeledBreakSucceeds = false;
            network.Break(client, client.modeledPot.minorBreakable, false);
            Check(ReadCurseState(client, ModeledMinorId) != null && PendingReports(client, ModeledMinorId) == 1
                && QueuedReports(client, ModeledMinorId) == 1, "break.unsuccessful-modeled-break-does-not-drop-state-or-reports");
            client.modeledPot.minorBreakable.ModeledBreakSucceeds = true;
            network.Break(client, client.modeledPot.minorBreakable, true);
            Check(registeredWithReports && client.modeledPot.minorBreakable.IsBroken && ReadCurseState(client, ModeledMinorId) == null,
                "break.successful-minor-postfix-drops-curse-state");
            Check(registeredWithReports && PendingReports(client, ModeledMinorId) == 0 && QueuedReports(client, ModeledMinorId) == 0,
                "break.successful-minor-postfix-drops-corresponding-kind13-reports");
            Check(ReadCurseState(client, ModeledMinorId + 1) != null && QueuedReports(client, ModeledMinorId + 1) == 1
                && client.pendingEnvironmentSends.Exists(delegate(byte[] packet) { return packet[25] == EnvironmentMinor; }),
                "break.other-object-curse-and-ordinary-minor-reports-are-retained");
            Check(client.modeledKickableBreakCalls == 0, "break.client-still-skips-old-host-publication-and-kickable-callback");
        }

        private static void FloorCleanup()
        {
            ModelNetwork network = new ModelNetwork();
            EtgMultiplayerPlugin host = network.endpoints[0], client = network.endpoints[1];
            client.modeledPot.ModeledLocalPlayers.Add(new PlayerController { ModeledOwnerSlot = 1 });
            network.Step(client, client.modeledPot, 0.02f);
            network.Pump();
            Time.unscaledTime += 0.8f;
            network.Step(client, client.modeledPot, 0f);
            client.environmentSendTokens = 0f;
            client.environmentSendTokenAt = Time.unscaledTime;
            Time.unscaledTime += 0.8f;
            client.environmentSendTokenAt = Time.unscaledTime;
            network.Step(client, client.modeledPot, 0f);
            bool activeBeforeClear = ReadCurseMask(host, ModeledMinorId) == 2 && PendingReports(client, ModeledMinorId) > 0
                && QueuedReports(client, ModeledMinorId) > 0 && ReadReportLedger(host, host.peers[new PeerHandle(1)]) != null;
            Check(activeBeforeClear, "floor.fixture-has-state-and-real-outstanding-reports");
            foreach (EtgMultiplayerPlugin endpoint in network.endpoints) endpoint.ClearEnvironmentState();
            Check(activeBeforeClear && ReadCurseState(host, ModeledMinorId) == null && ReadCurseState(client, ModeledMinorId) == null,
                "floor.real-clear-environment-clears-curse-state");
            Check(activeBeforeClear && client.pendingEnvironmentRequests.Count == 0 && client.pendingEnvironmentSends.Count == 0
                && client.environmentRequestCounter == 0, "floor.real-clear-environment-clears-kind13-reports-and-counter");
            Check(activeBeforeClear && ReadReportLedger(host, host.peers[new PeerHandle(1)]) == null
                && host.peers[new PeerHandle(1)].environmentLedger.Count == 0 && host.environmentStates.Count == 0
                && host.environmentFrozenIdByInstance.Count == 0, "floor.real-clear-environment-clears-report-ledger-and-minor-identity-state");
        }

        private static void DepartureAndHostReplay()
        {
            ModelNetwork network = new ModelNetwork();
            EtgMultiplayerPlugin host = network.endpoints[0], observer = network.endpoints[3];
            for (int slot = 1; slot <= 2; slot++)
            {
                EtgMultiplayerPlugin owner = network.endpoints[slot];
                owner.modeledPot.ModeledLocalPlayers.Add(new PlayerController { ModeledOwnerSlot = slot });
                network.Step(owner, owner.modeledPot, 0.02f);
                network.Pump();
            }
            bool twoOwnersPresent = ReadCurseMask(host, ModeledMinorId) == 6;
            Check(twoOwnersPresent, "departure.fixture-has-two-real-owner-reports");
            Peer departed = host.peers[new PeerHandle(1)];
            Check(ReadReportLedger(host, departed) != null, "departure.fixture-has-dedicated-connection-report-ledger");
            host.DiscardHostEnvironmentQueue(departed);
            Check(twoOwnersPresent && ReadReportLedger(host, departed) == null
                && ReadReportLedger(host, host.peers[new PeerHandle(2)]) != null,
                "departure.real-discard-clears-only-departed-report-ledger");
            host.peers.Remove(new PeerHandle(1));
            Instance = host;
            host.TickEnvironment(0.02f);
            network.Pump();
            Check(ReadCurseMask(host, ModeledMinorId) == 4 && ReadCurseMask(observer, ModeledMinorId) == 4,
                "departure.real-environment-tick-clears-only-departed-owner");
            ModeledDatagram before = network.LastPacket(0, MsgEnvironmentState, ExpectedCurseKind);
            Time.unscaledTime += 0.8f;
            host.TickEnvironment(0.02f);
            ModeledDatagram replay = network.LastPacket(0, MsgEnvironmentState, ExpectedCurseKind);
            network.Pump();
            Check(before != null && replay != null && !ReferenceEquals(before, replay)
                && replay.packet[26] == 4 && BitConverter.ToUInt32(before.packet, 12) == BitConverter.ToUInt32(replay.packet, 12),
                "departure.real-tick-periodically-republishes-current-mask");
            network.Frames(observer, 60);
            Check(observer.modeledPot.spriteAnimator.ModeledExcitedStarts == 1,
                "departure.periodic-echo-does-not-restart-observer-excited-clip");
            host.DiscardHostEnvironmentQueue(host.peers[new PeerHandle(2)]);
            host.peers.Remove(new PeerHandle(2));
            Instance = host;
            host.TickEnvironment(0.02f);
            network.Pump();
            network.Step(observer, observer.modeledPot, 0.02f);
            Check(twoOwnersPresent && ReadCurseMask(host, ModeledMinorId) == 0 && ReadCurseMask(observer, ModeledMinorId) == 0
                && observer.modeledPot.spriteAnimator.IsPlaying("curse_pot_idle"), "departure.last-owner-leaves-and-observer-idles");
        }

        private static void HeaderAndOtherMinorPaths()
        {
            ModelNetwork network = new ModelNetwork();
            EtgMultiplayerPlugin host = network.endpoints[0], client = network.endpoints[1];
            byte[] request = client.BuildEnvironmentRequestPacket(ModeledMinorId, ExpectedCurseKind, 0f, new Vector2(4f, 6f), 1);
            request[24] = EnvironmentTrapRequest;
            request[26] = 1;
            byte[] wrongMagic = (byte[])request.Clone();
            wrongMagic[0] ^= 1;
            byte[] oldProtocol = (byte[])request.Clone();
            oldProtocol[7] = 151;
            byte[] shortPacket = new byte[39];
            Array.Copy(request, shortPacket, shortPacket.Length);
            Check(!network.Deliver(client, host, wrongMagic) && !network.Deliver(client, host, oldProtocol)
                && !network.Deliver(client, host, shortPacket) && host.peers[new PeerHandle(1)].environmentLedger.Count == 0,
                "dispatch.real-magic-protocol-and-exact-header-admission");
            Check(network.Deliver(client, host, request), "dispatch.normal-kind13-header-is-admitted");
            network.Pump();
            Check(ReadCurseMask(host, ModeledMinorId) == 2 && ReadCurseMask(network.endpoints[2], ModeledMinorId) == 2,
                "dispatch.normal-header-reaches-real-bidirectional-kind13-handlers");
            MinorBreakable ordinary = network.AddPot(host, ModeledMinorId + 3, 12f, 6f).minorBreakable;
            int callbacks = host.modeledKickableBreakCalls;
            network.Break(host, ordinary, false);
            Check(ordinary.IsBroken && host.modeledKickableBreakCalls == callbacks + 1
                && host.environmentStates[ModeledMinorId + 3].destroyed, "minor.ordinary-host-break-keeps-existing-publication-and-kickable-call");
            MinorBreakable ordinaryClient = network.AddPot(client, ModeledMinorId + 4, 14f, 6f).minorBreakable;
            network.Break(client, ordinaryClient, true);
            ModeledDatagram damage = network.LastPacket(1, MsgEnvironmentState, EnvironmentMinor);
            Check(!ordinaryClient.IsBroken && ordinaryClient.ModeledBreakCalls == 0 && damage != null
                && damage.packet[24] == EnvironmentDamaged && BitConverter.ToSingle(damage.packet, 28) == 100000f,
                "minor.ordinary-client-break-keeps-existing-host-request-path");
            uint ordinaryTxn = damage == null ? 0 : BitConverter.ToUInt32(damage.packet, 12);
            Check(ReadCurseState(client, ModeledMinorId + 4) == null
                && client.pendingEnvironmentRequests.ContainsKey(ordinaryTxn), "minor.noncurse-break-has-real-old-request-before-replay");
            client.replayingEnvironment = true;
            network.Break(client, ordinaryClient, true);
            Check(ordinaryClient.IsBroken && client.pendingEnvironmentRequests.ContainsKey(ordinaryTxn)
                && ReadCurseMask(client, ModeledMinorId) == 2,
                "minor.successful-noncurse-replay-does-not-drop-old-request-or-other-curse-state");
            host.sessionStarted = false;
            MinorBreakable offline = new MinorBreakable();
            network.Break(host, offline, false);
            Check(offline.IsBroken && host.modeledKickableBreakCalls == callbacks + 1,
                "minor.offline-break-keeps-existing-modeled-native-path");
        }

        public static int Main()
        {
            Console.WriteLine("BOUNDARY STATIC CLR only; Unity, Harmony, transport and native Update/DoCurse are explicit models.");
            Console.WriteLine("MODEL_RESOURCES Idle=curse_pot_idle/6fps/4frames Excited=curse_pot_curse/8fps/6frames TimeToCursePoint=1.5; model, not pixel evidence.");
            Run("source-registration", SourceRegistration);
            Run("host-owner-presentation", HostOwnerPresentation);
            Run("cold-inactive-pots", ColdInactivePots);
            Run("client-owner-and-ack", ClientOwnerAndAck);
            Run("multiple-owners-and-own-echo", MultipleOwnersAndOwnEcho);
            Run("local-list-and-readiness", LocalListAndReadiness);
            Run("transactions-and-periodic-reports", TransactionsAndPeriodicReports);
            Run("report-ledger-isolation", ReportLedgerIsolation);
            Run("break-cleanup", BreakCleanup);
            Run("floor-cleanup", FloorCleanup);
            Run("departure-and-host-replay", DepartureAndHostReplay);
            Run("header-and-other-minor-paths", HeaderAndOtherMinorPaths);
            Console.WriteLine("CURSE_POT_PRESENTATION_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
