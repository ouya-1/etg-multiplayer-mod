using System;
using System.Diagnostics;
using EtgMultiplayer;

internal static class ReceivePoolTests
{
    private const int Iterations = 300000;
    private const int FirstSize = 65;
    private const int Sizes = WireProtocol.DatagramBudget - FirstSize + 1;

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }

    private static long Pass(ReceivedPacketPool pool, byte[] input, int iterations, Func<long> allocated, out int zero)
    {
        int checksum = 0;
        zero = 0;
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            int count = FirstSize + (iteration * 131 % Sizes);
            long before = allocated == null ? 0L : allocated();
            ReceivedPacket packet = pool.Rent(count);
            if (packet.count != count || packet.offset != 0 || packet.buffer.Length < count)
                throw new InvalidOperationException("Packet length / storage contract changed.");
            Buffer.BlockCopy(input, 0, packet.buffer, packet.offset, packet.count);
            checksum += packet.buffer[count - 1];
            pool.RecycleReceivedPacket(packet);
            if (allocated != null && allocated() == before) zero++;
        }
        return checksum;
    }

#if !BASELINE
    private static void Lifecycle()
    {
        var first = new ReceivedPacketPool();
        var other = new ReceivedPacketPool();
        ReceivedPacket held = first.Rent(67);
        byte[] storage = held.buffer;
        storage[66] = 91;
        held.offset = 3;
        held.lane = 2;
        held.connectionToken = 9;
        other.RecycleReceivedPacket(held);
        Require(held.Owner == first && held.count == 67 && storage[66] == 91, "foreign pool took a live lease");
        ReceivedPacket simultaneous = first.Rent(103);
        Require(simultaneous != held && simultaneous.buffer != storage, "second lease aliases a pending packet");
        simultaneous.Release();
        held.Release();
        held.Release();
        ReceivedPacket reused = first.Rent(125);
        Require(reused == held && reused.buffer == storage && reused.offset == 0 && reused.count == 125
            && reused.lane == 0 && reused.connectionToken == 0, "nearby sizes share capacity, not metadata");
        simultaneous = first.Rent(100);
        Require(simultaneous != reused && simultaneous.buffer != storage, "duplicate return queued the same packet twice");
        simultaneous.Release();
        first.Close();
        reused.Release();
        Require(reused.Owner == null && reused.buffer == null && reused.count == 0, "late return did not detach from closed pool");

        var wave = new ReceivedPacket[32];
        for (int index = 0; index < wave.Length; index++) wave[index] = other.Rent(320 + index);
        for (int index = 0; index < wave.Length; index++) wave[index].Release();
        Func<long> allocated = Counter();
        long before = allocated();
        for (int repeat = 0; repeat < 10000; repeat++)
        {
            for (int index = 0; index < wave.Length; index++) wave[index] = other.Rent(400 - index);
            for (int index = 0; index < wave.Length; index++) wave[index].Release();
        }
        Require(allocated() == before, "warmed 32 simultaneous leases in one class allocate");
        ReceivedPacket oversize = other.Rent(WireProtocol.DatagramBudget + 1);
        Require(oversize.count == oversize.buffer.Length, "oversize compatibility buffer not exact");
        oversize.Release();
        Console.WriteLine("PASS lease owner, concurrent storage, metadata, double return, closed pool, 32-slot wave and oversize");
    }
#endif

    private static Func<long> Counter()
    {
        return (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
    }

    private static int Main()
    {
        var pool = new ReceivedPacketPool();
        var input = new byte[WireProtocol.DatagramBudget];
        for (int index = 0; index < input.Length; index++) input[index] = (byte)(index % 251);
        Func<long> allocated = Counter();
        int zero;
        Pass(pool, input, Sizes * 3, allocated, out zero);
        long before = allocated();
        long checksum = Pass(pool, input, Iterations, allocated, out zero);
        long bytes = allocated() - before;
        var ticks = new long[5];
        for (int trial = 0; trial < ticks.Length; trial++)
        {
            long start = Stopwatch.GetTimestamp();
            int ignored;
            long measuredChecksum = Pass(pool, input, Iterations, null, out ignored);
            ticks[trial] = Stopwatch.GetTimestamp() - start;
            Require(measuredChecksum == checksum, "throughput runs changed payload");
        }
        Array.Sort(ticks);
        Console.WriteLine("RECEIVE_POOL lengths={0} ops={1} zero_ops={2} bytes={3} median_ops_s={4:F0} checksum={5}",
            Sizes, Iterations, zero, bytes, Iterations * (double)Stopwatch.Frequency / ticks[ticks.Length / 2], checksum);
#if BASELINE
        Require(zero < Iterations * .99, "baseline no longer demonstrates exact-bucket churn");
#else
        Require(zero >= Iterations * .99, "less than 99% of warmed receive operations allocate nothing");
        Lifecycle();
#endif
        return 0;
    }
}
