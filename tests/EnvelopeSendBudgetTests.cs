using System;
using System.Diagnostics;

namespace EtgMultiplayer
{
    internal static class EnvelopeSendBudgetTests
    {
        private static int Main()
        {
            byte[] inner = new byte[92];
            Guid session = new Guid("33112200-5544-7766-8899-aabbccddeeff");
#if CANDIDATE
            byte[] outer = EnvelopeCodec.RentForSend(inner, WireProtocol.ScopeFloor, 1, 7u, session, 3u);
            inner[20] = 191;
            byte[] nested = EnvelopeCodec.RentForSend(inner, WireProtocol.ScopeFloor, 2, 8u, Guid.Empty, 4u);
            if (ReferenceEquals(outer, nested) || outer[WireProtocol.EnvelopeSize + 20] == 191
                || nested[WireProtocol.EnvelopeSize + 20] != 191
                || EnvelopeCodec.ReadGuid(outer, WireProtocol.OffsetWireSessionId) != session
                || EnvelopeCodec.ReadGuid(nested, WireProtocol.OffsetWireSessionId) != Guid.Empty) return 1;
            EnvelopeCodec.ReturnAfterSend(nested);
            EnvelopeCodec.ReturnAfterSend(outer);
#endif
            Func<long> memory = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            byte[] packet = null;
            long before = 0, start = 0;
            for (int index = -3000; index < 100000; index++)
            {
                if (index == 0) { before = memory(); start = Stopwatch.GetTimestamp(); }
#if CANDIDATE
                packet = EnvelopeCodec.RentForSend(inner, WireProtocol.ScopeFloor, 8, 9u, session, 10u);
                EnvelopeCodec.ReturnAfterSend(packet);
#else
                packet = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, 8, 9u, session, 10u);
#endif
            }
            long elapsed = Stopwatch.GetTimestamp() - start;
            long allocated = memory() - before;
            if (packet.Length != WireProtocol.EnvelopeSize + inner.Length
                || EnvelopeCodec.ReadGuid(packet, WireProtocol.OffsetWireSessionId) != session) return 2;
            Console.WriteLine("ENVELOPE-SEND iterations=100000 bytes={0} elapsedMs={1:F2}",
                allocated, 1000.0 * elapsed / Stopwatch.Frequency);
#if CANDIDATE
            if (allocated != 0) return 3;
#endif
            return 0;
        }
    }
}
