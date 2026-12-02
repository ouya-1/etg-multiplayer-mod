using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float first, float second) { x = first; y = second; }
        public static Vector2 zero { get { return new Vector2(); } }
        public Vector3 ToVector3ZisY() { return new Vector3(x, y, y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float first, float second, float third) { x = first; y = second; z = third; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color red { get { return new Color(1, 0, 0, 1); } }
        public static bool operator ==(Color left, Color right) { return left.Equals(right); }
        public static bool operator !=(Color left, Color right) { return !left.Equals(right); }
        public override bool Equals(object other)
        {
            if (!(other is Color)) return false;
            Color value = (Color)other;
            return r == value.r && g == value.g && b == value.b && a == value.a;
        }
        public override int GetHashCode() { return r.GetHashCode(); }
    }
}

namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public MethodInfo Method;
        public HarmonyMethod(Type type, string name) { Method = AccessTools.Method(type, name, null); }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] arguments)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            return arguments == null ? type.GetMethod(name, flags) : type.GetMethod(name, flags, null, arguments, null);
        }
    }
    public sealed class Harmony
    {
        public static readonly Dictionary<string, HarmonyMethod> Prefixes = new Dictionary<string, HarmonyMethod>();
        public static readonly Dictionary<string, HarmonyMethod> Postfixes = new Dictionary<string, HarmonyMethod>();
        public static readonly Dictionary<string, HarmonyMethod> Finalizers = new Dictionary<string, HarmonyMethod>();
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null)
        {
            if (prefix != null) Prefixes[method.Name] = prefix;
            if (postfix != null) Postfixes[method.Name] = postfix;
            if (finalizer != null) Finalizers[method.Name] = finalizer;
        }
        public static void Invoke(string name, bool prefix, params object[] arguments)
        {
            HarmonyMethod hook;
            if ((prefix ? Prefixes : Postfixes).TryGetValue(name, out hook)) hook.Method.Invoke(null, arguments);
        }

        public static void InvokeScoped(string name, object instance, Action body)
        {
            HarmonyMethod finalizer;
            if (!Finalizers.TryGetValue(name, out finalizer))
            {
                Invoke(name, true, instance);
                body();
                Invoke(name, false);
                return;
            }
            object[] arguments = { instance, null };
            Invoke(name, true, arguments);
            Exception thrown = null;
            try { body(); }
            catch (Exception error) { thrown = error; }
            Exception result = (Exception)finalizer.Method.Invoke(null, new object[] { arguments[1], thrown });
            if (result != null) throw result;
        }
    }
}

public enum CoreDamageTypes { Fire }
public enum DamageCategory { Environment }
public enum CustomSynergyType { FIRE_IMMUNITY }
public static class BraveTime { public static float DeltaTime = 0.1f; }
public static class StringTableManager { public static string GetEnemiesString(string value) { return value; } }
public sealed class HealthHaver
{
    public float Modifier = 1, Damage;
    public int Calls;
    public float GetDamageModifierForType(CoreDamageTypes type) { return Modifier; }
    public void ApplyDamage(float amount, Vector2 direction, string source, CoreDamageTypes type,
        DamageCategory category, bool ignoreInvulnerabilityFrames)
    { Calls++; Damage += amount; }
}
public sealed class PixelCollider
{
    public Vector2 UnitBottomLeft = new Vector2(10.25f, 20.5f);
    public Vector2 UnitTopRight = new Vector2(11.75f, 22.25f);
}
public sealed class SpeculativeRigidbody { public PixelCollider HitboxPixelCollider = new PixelCollider(); }
public class BurnActor
{
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public partial class PlayerController : BurnActor
{
    public bool IsOnFire = true, IsEthereal, IsTalking, IsDodgeRolling, m_isFalling, Immune;
    public float CurrentFireMeterValue = 0.99f;
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return Immune; }
    public void IncreaseFire(float amount) { CurrentFireMeterValue += amount; }
}
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
}
public static class GlobalSparksDoer
{
    public enum SparksType { SPARKS_ADDITIVE_DEFAULT, EMBERS_SWIRLING }
    public sealed class Emission
    {
        public int Count;
        public Vector3 Min, Max;
        public float Angle, Magnitude, Variance;
        public float? Size, Lifetime;
        public Color? Color;
        public SparksType Type;
    }
    public static void DoRadialParticleBurst(int num, Vector3 minPosition, Vector3 maxPosition,
        float angleVariance, float baseMagnitude, float magnitudeVariance, float? startSize = null,
        float? startLifetime = null, Color? startColor = null, SparksType systemType = SparksType.SPARKS_ADDITIVE_DEFAULT)
    {
        HarmonyLib.Harmony.Invoke("DoRadialParticleBurst", true, num, minPosition, maxPosition,
            angleVariance, baseMagnitude, magnitudeVariance, startSize, startLifetime, startColor, systemType);
        EtgMultiplayerPlugin.Instance.Emissions.Add(new Emission {
            Count = num, Min = minPosition, Max = maxPosition, Angle = angleVariance,
            Magnitude = baseMagnitude, Variance = magnitudeVariance, Size = startSize,
            Lifetime = startLifetime, Color = startColor, Type = systemType });
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 10;
        public bool IsClient, hosting, sessionStarted = true, TransportReady = true;
        private bool TryCoalesceWorldBroadcast(byte[] packet) { return false; }
        public int mySlot;
        public ushort myFloor = 1, hostFloorCounter = 1;
        public uint sessionEpoch = 1, Binding, currentEnvelopeBinding;
        public Guid wireSessionId = new Guid("318e077c-2573-4b78-90f1-cdb2f2dc9c1c");
        public PeerHandle manualPeer = new PeerHandle { id = 100 };
        public bool HasManualPeer { get { return manualPeer.IsValid; } }
        public sealed class Peer
        {
            public int assignedSlot;
            public uint originBinding;
            public float lastRx;
            public bool sendable = true;
        }
        public readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        public readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        public sealed class ResetFrame { public int phase; }
        public sealed class ResetPlan
        {
            public bool worldStarted;
            public ResetFrame frame = new ResetFrame();
            public List<byte[]> worldPackets = new List<byte[]>();
        }
        public ResetPlan gunSoulReset;
        private long worldPacketsDroppedNoSession;
        public PlayerController Player = new PlayerController();
        public readonly List<GlobalSparksDoer.Emission> Emissions = new List<GlobalSparksDoer.Emission>();
        public readonly Dictionary<int, Queue<SendResult>> Results = new Dictionary<int, Queue<SendResult>>();
        public readonly List<Attempt> Attempts = new List<Attempt>();
        public sealed class Attempt
        {
            public byte[] Packet;
            public int Target;
            public SendResult Result;
            public TransportSendPolicy Policy;
        }
        public void Activate() { Instance = this; GameManager.Instance.PrimaryPlayer = Player; }
        public void Install() { Activate(); InstallPlayerBurnBurstHooks(new HarmonyLib.Harmony()); }
        public void Source(PlayerController player)
        {
            Activate();
            player.RunBurnSource();
        }
        public void Tick() { Activate(); TickPlayerBurnBurst(); }
        public long Counter(string name)
        { return (long)GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(this); }
        public void Reset(string name, params object[] arguments)
        {
            MethodInfo method = GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance);
            if (method == null) throw new Exception("missing lifecycle method " + name);
            method.Invoke(this, arguments);
        }
        private void LogBoth(string text) { }
        private void EnsureWireSession() { }
        private uint LocalOriginBinding() { return Binding; }
        private bool PeerSendable(PeerHandle target)
        { Peer peer; return !peers.TryGetValue(target, out peer) || peer.sendable; }
        private SendResult TrySendTo(byte[] packet, PeerHandle target)
        {
            TransportOpcodePolicy row;
            if (!EtgMultiplayerTransportPolicy.TryGet(packet[WireProtocol.EnvelopeSize + 4], out row))
                return SendResult.InvalidPacket;
            Queue<SendResult> results;
            SendResult result = Results.TryGetValue(target.id, out results) && results.Count > 0
                ? results.Dequeue() : SendResult.Sent;
            Attempts.Add(new Attempt { Packet = (byte[])packet.Clone(), Target = target.id, Result = result,
                Policy = new TransportSendPolicy { Channel = row.Channel, Delivery = row.Delivery } });
            if (result == SendResult.Sent || result == SendResult.BufferConsumed)
                BurnNetwork.Deliveries.Enqueue(new BurnNetwork.Delivery {
                    From = 100 + mySlot, To = target.id, Packet = (byte[])packet.Clone() });
            return result;
        }
        private void BroadcastPacket(byte[] packet)
        {
            foreach (KeyValuePair<PeerHandle, Peer> peer in peers)
                if (peer.Value.assignedSlot > 0 && peer.Value.lastRx < PeerTimeout && PeerSendable(peer.Key))
                    TrySendTo(packet, peer.Key);
        }
        public void Receive(byte[] packet, int source)
        {
            Activate();
            WireEnvelope envelope;
            string error;
            if (!EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error)) return;
            if (envelope.WireSessionId != wireSessionId || envelope.SessionEpoch != sessionEpoch
                || envelope.Floor != (IsClient ? myFloor : hostFloorCounter)) return;
            currentEnvelopeBinding = envelope.OriginBindingId;
            byte[] inner = new byte[envelope.InnerLength];
            Array.Copy(packet, envelope.InnerOffset, inner, 0, inner.Length);
            if (IsClient)
            {
                if (source == manualPeer.id) HandlePlayerBurnBurst(inner);
            }
            else HandlePlayerBurnBurstUplink(inner, peers[new PeerHandle { id = source }]);
        }
        __WORLD_MEMBERS__
    }
}

public static class BurnNetwork
{
    public sealed class Delivery { public int From, To; public byte[] Packet; }
    public static readonly Queue<Delivery> Deliveries = new Queue<Delivery>();
    public static EtgMultiplayerPlugin[] Players;
    public static void Start()
    {
        Time.unscaledTime = 0f;
        Deliveries.Clear();
        HarmonyLib.Harmony.Prefixes.Clear();
        HarmonyLib.Harmony.Postfixes.Clear();
        Players = new EtgMultiplayerPlugin[4];
        for (int slot = 0; slot < 4; slot++)
        {
            Players[slot] = new EtgMultiplayerPlugin { mySlot = slot, hosting = slot == 0,
                IsClient = slot != 0, Binding = (uint)(slot + 10) };
            Players[slot].Install();
        }
        foreach (EtgMultiplayerPlugin player in Players)
            for (int slot = 0; slot < 4; slot++)
            {
                EtgMultiplayerPlugin.Peer peer = new EtgMultiplayerPlugin.Peer {
                    assignedSlot = slot, originBinding = (uint)(slot + 10) };
                player.remotePlayers[slot] = peer;
                if (slot != player.mySlot) player.peers[new PeerHandle { id = 100 + slot }] = peer;
            }
    }
    public static void Drain()
    {
        while (Deliveries.Count > 0)
        {
            Delivery delivery = Deliveries.Dequeue();
            Players[delivery.To - 100].Receive(delivery.Packet, delivery.From);
        }
    }
    public static void Pump()
    {
        foreach (EtgMultiplayerPlugin player in Players) player.Tick();
        Drain();
        Players[0].Tick();
        Drain();
    }
}

public static class PlayerBurnBurstPipelineTests
{
    private static int failed, passed;
    private static void Check(bool condition, string reason) { if (!condition) throw new Exception(reason); }
    private static void Case(string name, Action body)
    {
        try { BurnNetwork.Start(); body(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception error) { failed++; Console.WriteLine("FAIL " + name + ": " + error.GetBaseException().Message); }
    }
    private static EtgMultiplayerPlugin Host { get { return BurnNetwork.Players[0]; } }
    private static EtgMultiplayerPlugin Guest { get { return BurnNetwork.Players[1]; } }
    private static int AttemptsTo(EtgMultiplayerPlugin plugin, int target)
    { return plugin.Attempts.FindAll(delegate(EtgMultiplayerPlugin.Attempt attempt) { return attempt.Target == target; }).Count; }
    private static byte[] Original(EtgMultiplayerPlugin producer)
    {
        producer.Source(producer.Player);
        producer.Tick();
        return producer.Attempts[0].Packet;
    }
    private static byte[] Event(byte owner, uint binding, uint sequence)
    {
        PlayerBurnBurstWire.Record record = new PlayerBurnBurstWire.Record {
            eventId = sequence, minX = 10.25f, minY = 20.5f, minZ = 20.5f,
            maxX = 11.75f, maxY = 22.25f, maxZ = 22.25f };
        byte[] inner = PlayerBurnBurstWire.Build(owner, new[] { record }, 0, 1, WireProtocol.Revision);
        return EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, 1, 1, Host.wireSessionId, binding);
    }
    public static int Main()
    {
        Case("source-shape", delegate {
            Original(Host); BurnNetwork.Pump();
            Check(Host.Player.healthHaver.Calls == 1 && Host.Player.healthHaver.Damage == 0.5f, "native damage once");
            foreach (EtgMultiplayerPlugin player in BurnNetwork.Players)
            {
                Check(player.Emissions.Count == 1, "one emission per endpoint");
                GlobalSparksDoer.Emission emission = player.Emissions[0];
                Check(emission.Count == 12 && emission.Color == Color.red && emission.Angle == 15
                    && emission.Magnitude == 2.25f && emission.Variance == 1 && emission.Size == null
                    && emission.Lifetime == null && emission.Type == GlobalSparksDoer.SparksType.SPARKS_ADDITIVE_DEFAULT,
                    "native radial parameters");
                Check(emission.Min.x == 10.25f && emission.Min.y == 20.5f && emission.Min.z == 20.5f
                    && emission.Max.x == 11.75f && emission.Max.y == 22.25f && emission.Max.z == 22.25f, "hitbox region");
                if (player.IsClient) Check(player.Player.healthHaver.Calls == 0
                    && player.Counter("playerBurnBurstCaptured") == 0, "consumer does not damage or recapture");
            }
        });
        Case("falling", delegate {
            Host.Player.m_isFalling = true; Original(Host); BurnNetwork.Pump();
            Check(Host.Player.healthHaver.Calls == 0 && Guest.Emissions.Count == 1, "falling burst outside damage gate");
        });
        Case("native-exclusions", delegate {
            Host.Player.CurrentFireMeterValue = 0.1f; Host.Source(Host.Player);
            Host.Player.CurrentFireMeterValue = 0.99f; Host.Player.Immune = true; Host.Source(Host.Player);
            Host.Player.Immune = false; Host.Player.IsOnFire = true; Host.Player.IsEthereal = true; Host.Source(Host.Player);
            Host.Player.IsEthereal = false; Host.Player.IsOnFire = true; Host.Player.IsTalking = true; Host.Source(Host.Player);
            BurnNetwork.Pump();
            Check(Host.Emissions.Count == 0 && Host.Attempts.Count == 0, "no inferred event");
        });
        Case("owner-attribution", delegate {
            Host.Source(new PlayerController()); BurnNetwork.Pump();
            Check(Host.Attempts.Count == 0 && Guest.Emissions.Count == 0, "secondary controller not attributed to local slot");
        });
        Case("nonradial-and-shape", delegate {
            Host.Activate();
            GlobalSparksDoer.DoRadialParticleBurst(12, new Vector3(), new Vector3(), 15, 2.25f, 1, null, null, Color.red);
            HarmonyLib.Harmony.InvokeScoped("LateUpdate", Host.Player, delegate {
                GlobalSparksDoer.DoRadialParticleBurst(30, new Vector3(), new Vector3(), 15, 2.25f, 1,
                    null, null, Color.red, GlobalSparksDoer.SparksType.EMBERS_SWIRLING);
            });
            BurnNetwork.Pump(); Check(Host.Attempts.Count == 0, "outside source scope and continuous-fire shape excluded");
        });
        Case("host-retry", delegate {
            Host.Results[102] = new Queue<SendResult>(new[] { SendResult.WouldBlock, SendResult.NotConnected, SendResult.Sent });
            Host.Source(Host.Player); Host.Tick(); BurnNetwork.Drain();
            Check(Guest.Emissions.Count == 1 && BurnNetwork.Players[2].Emissions.Count == 0, "partial first send");
            Time.unscaledTime = .06f; Host.Tick();
            Time.unscaledTime = .17f; Host.Tick(); BurnNetwork.Drain();
            Check(AttemptsTo(Host, 101) == 1 && AttemptsTo(Host, 103) == 1 && AttemptsTo(Host, 102) == 3,
                "only refused target retried");
            Check(BurnNetwork.Players[2].Emissions.Count == 1, "refused event retained");
        });
        Case("client-retry", delegate {
            Guest.Results[100] = new Queue<SendResult>(new[] { SendResult.WouldBlock, SendResult.BufferConsumed });
            Guest.Source(Guest.Player); Guest.Tick(); Time.unscaledTime = .06f;
            Guest.Tick(); BurnNetwork.Drain(); Host.Tick(); BurnNetwork.Drain();
            Check(Guest.Attempts.Count == 2 && Host.Emissions.Count == 1
                && BurnNetwork.Players[2].Emissions.Count == 1 && Guest.Emissions.Count == 1, "uplink retained and relayed once");
            Check(Host.Attempts[0].Packet[WireProtocol.OffsetOriginBinding] == Guest.Binding, "relay retains original binding");
        });
        Case("peer-gate", delegate {
            Host.peers[new PeerHandle { id = 102 }].sendable = false;
            Host.Source(Host.Player); Host.Tick(); BurnNetwork.Drain();
            Host.peers[new PeerHandle { id = 102 }].sendable = true;
            Time.unscaledTime = .06f;
            Host.Tick(); BurnNetwork.Drain();
            Check(Guest.Emissions.Count == 1 && BurnNetwork.Players[2].Emissions.Count == 1
                && AttemptsTo(Host, 101) == 1, "temporary peer gate retains target");
        });
        Case("target-reconnect", delegate {
            Host.Results[102] = new Queue<SendResult>(new[] { SendResult.WouldBlock });
            Host.Source(Host.Player); Host.Tick(); BurnNetwork.Drain();
            Host.peers[new PeerHandle { id = 102 }] = new EtgMultiplayerPlugin.Peer {
                assignedSlot = 2, originBinding = 92 };
            Time.unscaledTime = .06f;
            Host.Tick(); BurnNetwork.Drain();
            Check(AttemptsTo(Host, 102) == 1 && BurnNetwork.Players[2].Emissions.Count == 0,
                "same handle new peer does not receive pending old target event");
            Host.Player.CurrentFireMeterValue = 0.99f; Host.Source(Host.Player); Host.Tick(); BurnNetwork.Drain();
            Check(AttemptsTo(Host, 101) == 2 && BurnNetwork.Players[2].Emissions.Count == 1,
                "new events include replacement peer");
            Guest.Results[100] = new Queue<SendResult>(new[] { SendResult.WouldBlock });
            Guest.Source(Guest.Player); Guest.Tick();
            Guest.peers[Guest.manualPeer] = new EtgMultiplayerPlugin.Peer { assignedSlot = 0, originBinding = 90 };
            Time.unscaledTime += .06f;
            Guest.Tick();
            Check(Guest.Attempts.Count == 1, "same host handle replacement retires refused uplink target");
        });
        Case("same-peer-binding-retire", delegate {
            Host.Results[102] = new Queue<SendResult>(new[] { SendResult.WouldBlock });
            Host.Receive(Event(1, 11, 1), 101); Host.Tick(); BurnNetwork.Drain();
            EtgMultiplayerPlugin.Peer returning = Host.peers[new PeerHandle { id = 102 }];
            returning.originBinding = 92;
            Host.Reset("ClearPlayerBurnBurstSlot", 2);
            Time.unscaledTime = .06f;
            Host.Tick(); BurnNetwork.Drain();
            Check(AttemptsTo(Host, 102) == 1 && BurnNetwork.Players[2].Emissions.Count == 0,
                "same Peer object rebinding does not inherit the retired target event");
            Check(BurnNetwork.Players[3].Emissions.Count == 1 && Host.Emissions.Count == 1,
                "retiring target does not discard another slot's source event");
        });
        Case("dedupe", delegate {
            byte[] packet = Original(Guest); BurnNetwork.Pump();
            Host.Receive(packet, 101); Host.Receive(packet, 101); BurnNetwork.Pump();
            byte[] relay = Host.Attempts[0].Packet;
            BurnNetwork.Players[2].Receive(relay, 100); BurnNetwork.Players[2].Receive(relay, 100);
            Check(Host.Emissions.Count == 1 && BurnNetwork.Players[2].Emissions.Count == 1, "duplicate uplink and downlink");
        });
        Case("ordered-events", delegate {
            Host.Results[102] = new Queue<SendResult>(new[] { SendResult.WouldBlock, SendResult.WouldBlock, SendResult.Sent });
            Host.Source(Host.Player); Host.Tick();
            Host.Player.CurrentFireMeterValue = 0.99f; Host.Source(Host.Player);
            Time.unscaledTime = .06f;
            Host.Tick(); BurnNetwork.Drain();
            Check(Guest.Emissions.Count == 2 && BurnNetwork.Players[2].Emissions.Count == 0,
                "healthy target gets second event while another target is refused");
            Check(AttemptsTo(Host, 101) == 2 && AttemptsTo(Host, 102) == 2,
                "blocked target does not attempt second event before first accepted");
            Time.unscaledTime = .17f; Host.Tick(); BurnNetwork.Drain();
            Check(BurnNetwork.Players[2].Emissions.Count == 2 && Guest.Emissions.Count == 2,
                "refused target drains both in order without resending healthy target");
            List<EtgMultiplayerPlugin.Attempt> accepted = Host.Attempts.FindAll(
                delegate(EtgMultiplayerPlugin.Attempt attempt) { return attempt.Target == 102 && attempt.Result == SendResult.Sent; });
            Check(accepted.Count == 2 && BitConverter.ToUInt32(accepted[0].Packet, WireProtocol.EnvelopeSize + 8) == 1
                && BitConverter.ToUInt32(accepted[1].Packet, WireProtocol.EnvelopeSize + 8) == 2,
                "wire preserves per-target event order");
        });
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--allocation") >= 0) Case("blocked-target-hot-tick", delegate {
            for (int target = 101; target <= 103; target++)
                Host.peers[new PeerHandle { id = target }].sendable = false;
            Host.Source(Host.Player);
            for (int tick = 0; tick < 200; tick++) Host.Tick();
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (int tick = 0; tick < 10000; tick++) Host.Tick();
            long bytes = allocated() - before;
            Console.WriteLine("BURN_BLOCKED ticks=10000 bytes=" + bytes);
            Check(Host.Attempts.Count == 0 && bytes == 0, "blocked target ticks allocated or attempted a send");
            Host.peers[new PeerHandle { id = 102 }].sendable = true;
            Time.unscaledTime = .06f;
            Host.Tick(); BurnNetwork.Drain();
            Check(Host.Attempts.Count == 1 && BurnNetwork.Players[2].Emissions.Count == 1,
                "next tick releases previously blocked healthy target");
        });
        Case("policy", delegate {
            Original(Guest);
            Check(Guest.Attempts[0].Policy.Channel == ChannelId.Event
                && Guest.Attempts[0].Policy.Delivery == DeliveryKind.ReliableNoNagle, "D7 Event/ReliableNoNagle");
        });
        Case("slot-reuse", delegate {
            Host.Receive(Event(1, 11, 40), 101); Host.Tick(); BurnNetwork.Drain();
            Host.peers[new PeerHandle { id = 101 }].originBinding = 99;
            BurnNetwork.Players[2].remotePlayers[1].originBinding = 99;
            BurnNetwork.Players[3].remotePlayers[1].originBinding = 99;
            Host.Receive(Event(1, 99, 1), 101); Host.Tick(); BurnNetwork.Drain();
            Check(Host.Emissions.Count == 2 && BurnNetwork.Players[2].Emissions.Count == 2, "new binding accepts reset event id");
            Host.Receive(Event(1, 11, 41), 101);
            BurnNetwork.Players[2].Receive(Event(1, 11, 41), 100);
            Check(Host.Emissions.Count == 2 && BurnNetwork.Players[2].Emissions.Count == 2, "old binding excluded at both boundaries");
        });
        Case("invalid-input", delegate {
            byte[] packet = Event(1, 11, 1); packet[WireProtocol.EnvelopeSize + 7]--;
            Host.Receive(packet, 101);
            Host.Receive(Event(2, 12, 1), 101);
            byte[] malformed = Event(1, 11, 1); Array.Resize(ref malformed, malformed.Length - 1);
            Host.Receive(malformed, 101);
            Check(Host.Emissions.Count == 0, "old revision, forged slot and malformed envelope excluded");
        });
        Case("clear-session", delegate {
            Host.Results[102] = new Queue<SendResult>(new[] { SendResult.WouldBlock });
            Host.Source(Host.Player); Host.Tick(); BurnNetwork.Drain();
            Host.Reset("ClearPlayerBurnBurst"); Host.hostFloorCounter = 2; Host.Tick();
            Check(AttemptsTo(Host, 102) == 1, "old floor pending retired");
        });
        Case("clear-slot", delegate {
            Host.Receive(Event(1, 11, 1), 101);
            Host.Reset("ClearPlayerBurnBurstSlot", 1); Host.Tick();
            Check(Host.Attempts.Count == 0, "retired source relay removed");
        });
        Case("reset-barrier", delegate {
            Host.gunSoulReset = new EtgMultiplayerPlugin.ResetPlan { worldStarted = true };
            Host.Source(Host.Player); Host.Tick(); Check(Host.Attempts.Count == 0, "existing reset barrier");
            Host.gunSoulReset.frame.phase = 3; Host.Tick(); BurnNetwork.Drain();
            Check(Guest.Emissions.Count == 1, "pending event resumes after barrier");
        });
        Console.WriteLine("BURN_PIPELINE passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
