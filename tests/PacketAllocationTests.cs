using System;
using UnityEngine;

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime;
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float first, float second, float third)
        {
            x = first;
            y = second;
            z = third;
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks;
        private static int semanticFailures;
        private static int allocationFailures;
        private static byte[] packetSink;
        private static byte[] guidSink;
        private static Guid originSink;
        private static Func<long> allocatedBytes;
        private const int Iterations = 20000;
        private bool IsClient;
        private ushort myFloor, hostFloorCounter;
        private byte mySlot;

        private static void Check(bool condition, string label)
        {
            checks++;
            if (condition) return;
            semanticFailures++;
            Console.WriteLine("FAIL semantic " + label);
        }

        private static float FromBits(uint bits)
        {
            return BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
        }

        private static void CheckPosition(byte[] packet, uint first, uint second, uint third)
        {
            Check(BitConverter.ToUInt32(packet, 8) == first, "position x bits");
            Check(BitConverter.ToUInt32(packet, 12) == second, "position y bits");
            Check(BitConverter.ToUInt32(packet, 16) == third, "position z bits");
        }

        private static void CheckHeadersAndPoses()
        {
            uint[] patterns = { 0u, 0x80000000u, 0x3F800000u, 0xC0200000u, 0x7F800000u,
                0xFF800000u, 0x7FC12345u, 0xFFC54321u, 0x7F7FFFFFu, 0xFF7FFFFFu,
                1u, 0x80000001u, 0x007FFFFFu, 0x00800000u };
            ushort[] floors = { 0, 1, 0x1234, ushort.MaxValue };
            uint[] ordinals = { 0u, 1u, 0x12345678u, 0x80000000u, uint.MaxValue };
            byte[] header = new byte[56];
            for (int index = 0; index < header.Length; index++) header[index] = 0xA5;
            for (int sample = 0; sample < patterns.Length; sample++)
            {
                uint first = patterns[sample];
                uint second = patterns[(sample + 1) % patterns.Length];
                uint third = patterns[(sample + 2) % patterns.Length];
                Vector3 position = new Vector3(FromBits(first), FromBits(second), FromBits(third));
                ushort floor = floors[sample % floors.Length];
                uint sequence = ordinals[sample % ordinals.Length];
                uint tick = ordinals[(sample + 1) % ordinals.Length];
                byte slot = (byte)(sample % 2 == 0 ? 0 : 255);
                byte flags = (byte)(255 - sample);
                byte clip = (byte)(sample + 1);
                byte frame = (byte)(255 - sample);
                byte scale = (byte)(sample * 17);
                header[20] = 0xFF;
                WritePacketHeader(header, 0x02, slot, position, flags, clip, floor);
                Check(header.Length == 56 && BitConverter.ToUInt32(header, 0) == 0x4D475445u,
                    "reused header magic and length");
                Check(header[4] == 0x02 && header[5] == slot && header[6] == flags && header[7] == clip,
                    "reused header byte fields");
                CheckPosition(header, first, second, third);
                Check(header[20] == 0 && header[21] == 0xA5, "header frame reset and scale untouched");
                Check(BitConverter.ToUInt16(header, 22) == floor, "header floor");
                bool tailPreserved = true;
                for (int offset = 24; offset < header.Length; offset += 8)
                    tailPreserved &= BitConverter.ToUInt64(header, offset) == 0xA5A5A5A5A5A5A5A5ul;
                Check(tailPreserved, "reused header tail untouched");
                byte[] control = BuildPacket(0x06, slot, position, flags, clip, floor);
                Check(control.Length == 24 && control[4] == 0x06 && control[20] == 0 && control[21] == 0,
                    "fresh control header size and default bytes");
                CheckPosition(control, first, second, third);

                byte[] pose = BuildPlayerStatePacket(slot, position, flags, clip, frame, scale, floor, sequence, tick);
                Check(pose.Length == PlayerStatePacketSize && pose.Length == 96, "pose wire length");
                Check(BitConverter.ToUInt32(pose, 0) == 0x4D475445u && pose[4] == 0x01, "pose magic and type");
                Check(pose[5] == slot && pose[6] == flags && pose[7] == clip && pose[20] == frame && pose[21] == scale,
                    "pose byte fields");
                CheckPosition(pose, first, second, third);
                Check(BitConverter.ToUInt16(pose, 22) == floor, "pose floor");
                Check(BitConverter.ToUInt32(pose, 24) == sequence && BitConverter.ToUInt32(pose, 28) == tick,
                    "pose sequence and source tick");
                bool footerEmpty = true;
                for (int offset = 32; offset < pose.Length; offset += 4)
                    footerEmpty &= BitConverter.ToUInt32(pose, offset) == 0;
                Check(footerEmpty, "pose footer initially zero");
                byte[] next = BuildPlayerStatePacket(7, new Vector3(), 0, 0, 0, 0, 0, 7, 9);
                Check(!object.ReferenceEquals(pose, next) && !object.ReferenceEquals(pose, control), "pose owns new buffer");
                next[5] = 42;
                Check(pose[5] == slot && BitConverter.ToUInt32(pose, 24) == sequence, "previous pose survives next write");
            }
        }

        private static void CheckEnvelopes()
        {
            Guid session = new Guid("01234567-89ab-cdef-0123-456789abcdef");
            int[] lengths = { 0, 5, 9, 255, 256, WireProtocol.MaxInnerPayload };
            uint[] epochs = { 0u, 1u, 0x12345678u, 0x80000000u, uint.MaxValue };
            ushort[] floors = { 0, 1, 0x1234, ushort.MaxValue };
            byte[] scopes = { WireProtocol.ScopeControl, WireProtocol.ScopeRun, WireProtocol.ScopeFloor };
            byte[] types = { 0x02, 0x42, 0x01 };
            foreach (int length in lengths)
            {
                for (int sample = 0; sample < epochs.Length; sample++)
                {
                    for (int scopeIndex = 0; scopeIndex < scopes.Length; scopeIndex++)
                    {
                        byte[] inner = new byte[length];
                        if (length >= 5)
                        {
                            ProjectileWire.WriteUInt32(inner, 0, 0x4D475445u);
                            inner[4] = types[scopeIndex];
                        }
                        if (length >= 9) ProjectileWire.WriteUInt32(inner, length - 4, 0x89ABCDEFu);
                        ushort floor = floors[sample % floors.Length];
                        uint epoch = epochs[sample];
                        uint binding = epochs[(sample + 1) % epochs.Length];
                        Guid currentSession = sample == 0 ? Guid.Empty : session;
                        byte[] packet = EnvelopeCodec.Write(inner, scopes[scopeIndex], floor, epoch, currentSession, binding);
                        Check(packet.Length == 36 + length, "envelope length");
                        Check(BitConverter.ToUInt32(packet, 0) == 0x4D475445u && packet[4] == 0x0F,
                            "envelope magic and type");
                        Check(packet[5] == scopes[scopeIndex] && BitConverter.ToUInt16(packet, 6) == floor,
                            "envelope scope and floor");
                        Check(BitConverter.ToUInt32(packet, 8) == epoch && BitConverter.ToUInt32(packet, 28) == binding,
                            "envelope epoch and binding");
                        Check(EnvelopeCodec.ReadGuid(packet, 12) == currentSession, "envelope guid layout");
                        Check(BitConverter.ToUInt16(packet, 32) == length && BitConverter.ToUInt16(packet, 34) == 0,
                            "envelope inner length and reserved");
                        if (length >= 5)
                        {
                            WireEnvelope decoded;
                            string error;
                            Check(EnvelopeCodec.TryRead(packet, packet.Length, out decoded, out error), "envelope decoder accepts");
                            Check(decoded.Scope == scopes[scopeIndex] && decoded.Floor == floor && decoded.SessionEpoch == epoch
                                && decoded.OriginBindingId == binding && decoded.WireSessionId == currentSession
                                && decoded.InnerOffset == 36 && decoded.InnerLength == length, "decoded envelope fields");
                            Check(BitConverter.ToUInt32(packet, decoded.InnerOffset) == 0x4D475445u
                                && packet[decoded.InnerOffset + 4] == types[scopeIndex], "copied payload header");
                            inner[4] = 0xEE;
                            Check(packet[40] == types[scopeIndex], "envelope does not alias input");
                        }
                        if (length >= 9) Check(BitConverter.ToUInt32(packet, packet.Length - 4) == 0x89ABCDEFu, "payload end");
                        byte[] next = EnvelopeCodec.Write(inner, scopes[scopeIndex], 0, 0, Guid.Empty, 0);
                        Check(!object.ReferenceEquals(packet, next) && !object.ReferenceEquals(packet, inner), "envelope owns new buffer");
                        next[5] = 0xEE;
                        Check(packet[5] == scopes[scopeIndex] && BitConverter.ToUInt32(packet, 8) == epoch,
                            "previous envelope survives next write");
                    }
                }
            }
        }

        private static void CheckOriginKeys()
        {
            uint[] bindings = { 0u, 1u, 0xFFFFu, 0x12345678u, 0x7FFFFFFFu, 0x80000000u, 0x89ABCDEFu, uint.MaxValue };
            foreach (uint binding in bindings)
            {
                string expectedText = binding.ToString("x8") + "-524f-4749-0000-000000000000";
                Guid expected = new Guid(expectedText);
                Guid actual = WireProtocol.OriginKey(binding);
                Check(actual.ToString() == expectedText, "origin key string layout");
                Check(actual == expected && actual != Guid.Empty, "origin key full value");
                Check(actual.GetHashCode() == expected.GetHashCode(), "origin key dictionary hash");
                Check(WireProtocol.OriginKey(binding) == actual, "origin key repeatable");
                Check(WireProtocol.OriginKey(binding ^ 1u) != actual, "origin key binding distinguishes value");
            }
        }

        private static void CheckPoseSendPrefix()
        {
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            sender.mySlot = 3;
            sender.myFloor = 0x1234;
            sender.hostFloorCounter = ushort.MaxValue;
            sender.playerStateSendSeq = uint.MaxValue;
            Time.unscaledTime = 12.5f;
            Vector3 position = new Vector3(1.25f, -2.5f, FromBits(0x80000000u));
            byte[] host = sender.SamplePoseSendPrefix(position, 7, 8, 9, 10);
            Check(sender.playerStateSendSeq == 0 && sender.playerStateSourceTick == 12500u && sender.poseTx == 1,
                "send prefix advances sequence tick and count");
            Check(host[5] == 3 && host[6] == 7 && host[7] == 8 && host[20] == 9 && host[21] == 10,
                "send prefix preserves pose arguments");
            Check(BitConverter.ToUInt16(host, 22) == ushort.MaxValue && BitConverter.ToUInt32(host, 24) == 0
                && BitConverter.ToUInt32(host, 28) == 12500u, "host send prefix wire fields");
            CheckPosition(host, 0x3FA00000u, 0xC0200000u, 0x80000000u);
#if REUSED_POSE
            for (int offset = 32; offset < host.Length; offset++) host[offset] = 0xFF;
#endif
            sender.IsClient = true;
            Time.unscaledTime = 12.75f;
            byte[] client = sender.SamplePoseSendPrefix(position, 7, 8, 9, 10);
            Check(sender.poseTx == 2 && BitConverter.ToUInt16(client, 22) == 0x1234
                && BitConverter.ToUInt32(client, 24) == 1 && BitConverter.ToUInt32(client, 28) == 12750u,
                "client send prefix keeps own floor sequence and tick");
#if REUSED_POSE
            Check(ReferenceEquals(host, client), "the host and client samples use the same scratch");
            byte[] fresh = BuildPlayerStatePacket(3, position, 7, 8, 9, 10, 0x1234, 1, 12750);
            bool equal = fresh.Length == client.Length;
            for (int offset = 0; equal && offset < fresh.Length; offset++) equal = fresh[offset] == client[offset];
            Check(equal, "reused pose matches fresh wire bytes and clears every stale footer byte");
#endif
        }

        private static long Measure(Action action)
        {
            for (int warmup = 0; warmup < 4096; warmup++) action();
            long before = allocatedBytes();
            for (int iteration = 0; iteration < Iterations; iteration++) action();
            return allocatedBytes() - before;
        }

        private static void CheckAllocation(string name, Action action, Action required, long legacyBytes)
        {
            long requiredBytes = Measure(required);
            long actualBytes = Measure(action);
            checks++;
            if (actualBytes != requiredBytes)
            {
                allocationFailures++;
                Console.WriteLine("FAIL allocation " + name);
            }
            Console.WriteLine("ALLOC {0} iterations={1} actual={2} required={3} excess={4} legacyTemporaryBytes={5}",
                name, Iterations, actualBytes, requiredBytes, actualBytes - requiredBytes, legacyBytes);
        }

        public static int Main(string[] arguments)
        {
            bool supplementOnly = arguments.Length > 0 && arguments[0] == "supplement";
            if (!supplementOnly)
            {
                CheckHeadersAndPoses();
                CheckEnvelopes();
            }
            CheckOriginKeys();
            CheckPoseSendPrefix();
            allocatedBytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            byte[] inner = new byte[PlayerStatePacketSize];
            byte[] header = new byte[56];
            Guid session = new Guid("01234567-89ab-cdef-0123-456789abcdef");
            Vector3 position = new Vector3(1.25f, -2.5f, FromBits(0x80000000u));
            long scalarBytes = Measure(delegate { packetSink = new byte[4]; });
            Check(Measure(delegate { packetSink = new byte[2]; }) == scalarBytes, "scalar allocation calibration");
            if (!supplementOnly)
            {
                CheckAllocation("envelope", delegate {
                    packetSink = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, ushort.MaxValue, uint.MaxValue, session, 0x89ABCDEFu);
                }, delegate {
                    packetSink = new byte[WireProtocol.EnvelopeSize + inner.Length];
                }, 6 * scalarBytes);
                CheckAllocation("header", delegate {
                    WritePacketHeader(header, 0x02, 255, position, 255, 255, ushort.MaxValue);
                }, delegate { }, 5 * scalarBytes);
                CheckAllocation("pose", delegate {
                    packetSink = BuildPlayerStatePacket(255, position, 255, 255, 255, 255, ushort.MaxValue, uint.MaxValue, 0x89ABCDEFu);
                }, delegate { packetSink = new byte[PlayerStatePacketSize]; }, 7 * scalarBytes);
            }
            long guidArrayBytes = Measure(delegate { guidSink = new byte[16]; });
            CheckAllocation("origin-key", delegate {
                originSink = WireProtocol.OriginKey(0x89ABCDEFu);
            }, delegate { }, scalarBytes + guidArrayBytes);
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            CheckAllocation("pose-send-prefix", delegate {
                packetSink = sender.SamplePoseSendPrefix(position, 7, 8, 9, 10);
#if REUSED_POSE
            }, delegate { }, 3 * scalarBytes);
#else
            }, delegate {
                packetSink = BuildPlayerStatePacket(0, position, 7, 8, 9, 10, 0, sender.playerStateSendSeq, sender.playerStateSourceTick);
            }, 3 * scalarBytes);
#endif
            GC.KeepAlive(packetSink);
            GC.KeepAlive(guidSink);
            GC.KeepAlive(header);
            GC.KeepAlive(originSink);
            Console.WriteLine("PACKET_ALLOCATION checks={0} semanticFailures={1} allocationFailures={2} native=false",
                checks, semanticFailures, allocationFailures);
            return semanticFailures == 0 && allocationFailures == 0 ? 0 : 1;
        }
    }
}
