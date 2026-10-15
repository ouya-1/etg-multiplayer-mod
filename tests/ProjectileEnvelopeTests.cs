using System;
using System.Diagnostics;
using System.Reflection;

namespace EtgMultiplayer
{
    // Only dispatch sinks, peer identity and unrelated payload families are fixtures.
    // The runner extracts the complete envelope validator and identity-gated handler.
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int Value;
        public bool Equals(PeerHandle other) { return Value == other.Value; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgGoopOps = 0x48, MsgGoopBaselineBegin = 0x4D,
            MsgGoopChunk = 0x4E, MsgGoopBaselineEnd = 0x4F, MsgPlayerViewport = 0x7B,
            MsgEnemyDeath = 0x1A;
        private enum FloorPacketTraceGate { Epoch, Wire, Floor, PoseRoute, Source, Dispatch }
        private bool IsClient = true, sessionStarted = true;
        private int myFloor = 7, hostFloorCounter = 7;
        private uint sessionEpoch = 3, currentEnvelopeBinding;
        private Guid wireSessionId = TestSession;
        private PeerHandle manualPeer = new PeerHandle { Value = 1 };
        private long envelopeRejects, envelopeSessionRejects, wireSessionRejects, envelopeFloorRejects;
        private long envChunkEpochRejectsEver, envBeginEpochRejectsEver, envEndEpochRejectsEver;
        private long envDeathEpochRejectsEver, envRemoveEpochRejectsEver, envSessionGoopOpRejects;
        private long envChunkWireRejectsEver, envBeginWireRejectsEver, envEndWireRejectsEver;
        private long envFloorRejectsChunk, envChunkFloorRejectsEver, envBeginFloorRejectsEver,
            envEndFloorRejectsEver, envFloorGoopOpRejects;
        private long envSrcMismatch, envSrcMismatchChunk, envChunkToDispatch;
        private int dispatches, hostDispatches, poses, invalid;
        private byte[] dispatched;
        private FloorPacketTraceGate lastGate;

        private static readonly Guid TestSession = new Guid("01234567-89ab-cdef-1020-304050607080");
        private static int checks, failures;
        private static Func<long> allocatedBytes;
        private static byte[] allocationSink;
        private static Guid guidSink;

        private static bool IsWorldPayload(byte type)
        { return type == MsgProjectileSnapshot || type == MsgProjectileRemove; }
        private void ProfileInvalidPacket(byte type) { invalid++; }
        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate) { lastGate = gate; }
        private void ViewportGateRejected(string reason, string detail)
        { throw new InvalidOperationException("Unrelated viewport path entered."); }
        private void ApplyEnvelopedRemotePose(byte[] inner, PeerHandle source, WireEnvelope envelope) { poses++; }
        private void HandleWorldPacket(byte[] inner, PeerHandle source) { dispatches++; dispatched = inner; }
        private void HandleClientWorldPacket(byte[] inner, PeerHandle source) { hostDispatches++; dispatched = inner; }

        private bool Receive(byte[] packet, int source)
        {
            if (!IsCompleteWorldEnvelope(packet)) return false;
            HandleWorldEnvelope(packet, new PeerHandle { Value = source });
            return true;
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }

        private static void Case(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception e) { failures++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
        }

        private static byte[] Payload(int count, int length)
        {
            byte[] data = new byte[length];
            if (length >= 4) Array.Copy(BitConverter.GetBytes(Magic), data, 4);
            if (length > 4) data[4] = MsgProjectileSnapshot;
            if (length > 6) data[6] = (byte)count;
            if (length >= 12) Array.Copy(BitConverter.GetBytes(0xFE123456u), 0, data, 8, 4);
            for (int i = 12; i < length; i++) data[i] = (byte)(i * 37);
            return data;
        }

        private static byte[] Wrap(byte[] inner)
        { return EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, 7, 3, TestSession, 0x12345678); }

        // Independent reference keeps the actual unwrapped shape switch as the oracle.
        private static bool CopiedShape(byte[] packet)
        {
            WireEnvelope envelope;
            string error;
            if (!EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error)) return false;
            byte type = packet[WorldEnvelopeSize + 4];
            if (!IsWorldPayload(type) && type != MsgPlayerState) return false;
            byte[] inner = new byte[envelope.InnerLength];
            Array.Copy(packet, envelope.InnerOffset, inner, 0, inner.Length);
            return IsCompletePacket(inner);
        }

        private static bool EqualBytes(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
            return true;
        }

        private static long Measure(string name, int iterations, Action action)
        {
            Require(allocatedBytes != null, "CLR per-thread allocation counter unavailable.");
            for (int i = 0; i < 128; i++) action();
            long started = Stopwatch.GetTimestamp();
            long before = allocatedBytes();
            for (int i = 0; i < iterations; i++) action();
            long bytes = allocatedBytes() - before;
            double ms = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
            Console.WriteLine("PERF " + name + " iterations=" + iterations + " allocatedBytes=" + bytes
                + " elapsedMs=" + ms.ToString("F4", System.Globalization.CultureInfo.InvariantCulture));
            return bytes;
        }

        public static int Main()
        {
            MethodInfo counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            if (counter != null) allocatedBytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);

            Case("guid-fixed-byte-layout-and-offset", delegate {
                byte[] bytes = { 99, 98, 0x67, 0x45, 0x23, 0x01, 0xAB, 0x89, 0xEF, 0xCD,
                    0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70, 0x80, 97 };
                Require(EnvelopeCodec.ReadGuid(bytes, 2) == TestSession, "GUID mixed-endian fields changed.");
                Require(EnvelopeCodec.ReadGuid(new byte[16], 0) == Guid.Empty, "Empty GUID changed.");
            });
            Case("guid-randomized-reference", delegate {
                Random random = new Random(25126);
                for (int n = 0; n < 256; n++)
                {
                    int offset = n % 37;
                    byte[] bytes = new byte[offset + 19], value = new byte[16];
                    random.NextBytes(bytes);
                    Array.Copy(bytes, offset, value, 0, 16);
                    Require(EnvelopeCodec.ReadGuid(bytes, offset) == new Guid(value), "GUID mismatch at " + n);
                }
            });
            Case("snapshot-shape-parity-all-counts-and-boundaries", delegate {
                for (int count = 0; count <= 255; count++)
                {
                    int required = 12 + ProjectileRecordSize * count;
                    int[] lengths = { 5, 6, 7, 8, 11, 12, required - 1, required, required + 1,
                        WireProtocol.MaxInnerPayload };
                    foreach (int length in lengths)
                    {
                        if (length < 5 || length > WireProtocol.MaxInnerPayload) continue;
                        byte[] packet = Wrap(Payload(count, length));
                        bool expected = length >= 12 && count <= 24 && length >= required;
                        Require(IsCompleteWorldEnvelope(packet) == expected, "Shape mismatch count/length " + count + "/" + length);
                        Require(IsCompleteWorldEnvelope(packet) == CopiedShape(packet), "Copied validator disagreement.");
                    }
                }
            });
            Case("inner-magic-never-bypassed", delegate {
                for (int i = 0; i < 4; i++)
                {
                    byte[] packet = Wrap(Payload(1, 60));
                    packet[WorldEnvelopeSize + i] ^= 0x80;
                    Require(!IsCompleteWorldEnvelope(packet), "Corrupt inner magic byte accepted: " + i);
                }
            });
            Case("outer-magic-scope-reserved-and-length", delegate {
                int[] offsets = { 0, 1, 2, 3, 5, 32, 33, 34, 35 };
                foreach (int offset in offsets)
                {
                    byte[] packet = Wrap(Payload(1, 60));
                    packet[offset] ^= 0x80;
                    Require(!IsCompleteWorldEnvelope(packet), "Corrupt envelope accepted: " + offset);
                }
                byte[] wrongScope = Wrap(Payload(1, 60));
                wrongScope[5] = WireProtocol.ScopeRun;
                Require(!IsCompleteWorldEnvelope(wrongScope), "Floor snapshot in run scope accepted.");
            });
            Case("truncated-envelope-does-not-dispatch", delegate {
                byte[] packet = Wrap(Payload(2, 108));
                for (int length = 0; length < packet.Length; length++)
                {
                    byte[] truncated = new byte[length];
                    Array.Copy(packet, truncated, length);
                    EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                    Require(!plugin.Receive(truncated, 1) && plugin.dispatches == 0, "Truncation dispatched: " + length);
                }
            });
            Case("unwrapped-shape-keeps-count-cap-and-tail-rule", delegate {
                Require(IsCompletePacket(Payload(0, 12)), "Zero-record shape changed.");
                Require(IsCompletePacket(Payload(1, 65)), "Previously valid trailing bytes rejected.");
                Require(!IsCompletePacket(Payload(25, 12 + 25 * 48)), "More than 24 records accepted.");
                Require(!IsCompletePacket(Payload(1, 59)), "Short record accepted.");
            });
            Case("nonprojectile-fallback-and-payload-whitelist", delegate {
                byte[] inner = Payload(2, 16);
                inner[4] = MsgProjectileRemove;
                Require(IsCompleteWorldEnvelope(Wrap(inner)), "Removal fallback no longer validates.");
                inner[6] = 3;
                Require(!IsCompleteWorldEnvelope(Wrap(inner)), "Short removal accepted.");
                inner[4] = 0x10;
                Require(!IsCompleteWorldEnvelope(Wrap(inner)), "Unlisted fixture payload accepted.");
            });
            Case("dispatch-preserves-owned-copy-and-origin", delegate {
                byte[] inner = Payload(24, 12 + 24 * 48), packet = Wrap(inner);
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Require(plugin.Receive(packet, 1) && plugin.dispatches == 1, "Valid snapshot not dispatched.");
                Require(EqualBytes(inner, plugin.dispatched) && !ReferenceEquals(packet, plugin.dispatched), "Dispatch bytes changed.");
                Require(plugin.currentEnvelopeBinding == 0x12345678 && plugin.lastGate == FloorPacketTraceGate.Dispatch,
                    "Origin or dispatch trace changed.");
                packet[WorldEnvelopeSize + 12] ^= 1;
                Require(EqualBytes(inner, plugin.dispatched), "Received storage was retained instead of copied.");
            });
            Case("session-epoch-gate-preserved", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                byte[] packet = Wrap(Payload(1, 60)); packet[8] ^= 1;
                plugin.Receive(packet, 1);
                Require(plugin.dispatches == 0 && plugin.envelopeSessionRejects == 1, "Epoch gate bypassed.");
            });
            Case("inactive-session-gate-preserved", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { sessionStarted = false };
                plugin.Receive(Wrap(Payload(1, 60)), 1);
                Require(plugin.dispatches == 0 && plugin.envelopeSessionRejects == 1, "Inactive session accepted gameplay.");
            });
            Case("wire-session-gate-preserved", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                byte[] packet = Wrap(Payload(1, 60)); packet[12] ^= 1;
                plugin.Receive(packet, 1);
                Require(plugin.dispatches == 0 && plugin.wireSessionRejects == 1, "Wire identity gate bypassed.");
            });
            Case("floor-gate-preserved", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                byte[] packet = Wrap(Payload(1, 60)); packet[6] ^= 1;
                plugin.Receive(packet, 1);
                Require(plugin.dispatches == 0 && plugin.envelopeFloorRejects == 1, "Floor gate bypassed.");
            });
            Case("source-gate-preserved", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.Receive(Wrap(Payload(1, 60)), 2);
                Require(plugin.dispatches == 0 && plugin.envSrcMismatch == 1, "Non-host source accepted.");
            });
            Case("invalid-envelope-handler-gate-preserved", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                byte[] packet = Wrap(Payload(1, 60)); packet[34] = 1;
                plugin.HandleWorldEnvelope(packet, plugin.manualPeer);
                Require(plugin.dispatches == 0 && plugin.invalid == 1 && plugin.envelopeRejects == 1, "Handler parser bypassed.");
            });
            Case("host-and-pose-routing-preserved", delegate {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { IsClient = false };
                host.Receive(Wrap(Payload(1, 60)), 2);
                Require(host.dispatches == 0 && host.hostDispatches == 1, "Host routing changed.");
                EtgMultiplayerPlugin pose = new EtgMultiplayerPlugin { sessionStarted = false };
                byte[] inner = Payload(0, 12); inner[4] = MsgPlayerState;
                pose.HandleWorldEnvelope(Wrap(inner), pose.manualPeer);
                Require(pose.poses == 1 && pose.dispatches == 0, "Pre-session pose routing changed.");
            });
            Case("guid-read-allocates-no-temporary-array", delegate {
                byte[] packet = Wrap(Payload(24, 1164));
                long bytes = Measure("guid-read", 5000, delegate { guidSink = EnvelopeCodec.ReadGuid(packet, 12); });
                Require(bytes == 0 && guidSink == TestSession, "GUID temporary allocation: " + bytes);
            });
            Case("snapshot-shape-allocates-no-inner-copy", delegate {
                byte[] packet = Wrap(Payload(24, 1164));
                long bytes = Measure("snapshot-shape", 5000, delegate {
                    if (!IsCompleteWorldEnvelope(packet)) throw new InvalidOperationException("Hot packet rejected.");
                });
                Require(bytes == 0, "Validation temporary allocation: " + bytes);
            });
            Case("snapshot-receive-allocates-only-dispatch-copy", delegate {
                byte[] packet = Wrap(Payload(24, 1164));
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                long copy = Measure("one-owned-copy", 5000, delegate { allocationSink = new byte[1164]; });
                long actual = Measure("shape-plus-handler", 5000, delegate { plugin.Receive(packet, 1); });
                Require(actual == copy && EqualBytes(Payload(24, 1164), plugin.dispatched),
                    "Expected one owned dispatch copy only, actual=" + actual + " reference=" + copy);
                GC.KeepAlive(allocationSink);
            });
            Console.WriteLine("PROJECTILE_ENVELOPE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
