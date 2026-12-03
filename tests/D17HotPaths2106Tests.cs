using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine { }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PlayerShot { }
        private sealed class PlayerShotProductionEntry
        {
            public PlayerShot local = null;
            public object owner = null;
            public uint id, sampleMillis = 0U;
            public byte[] header = null, endHeader, record = null;
        }

        private byte[] BuildPlayerShotEndsPacket(List<uint> ids, object owner) { throw new NotSupportedException(); }
        private byte[] BuildPlayerShotPacket(List<PlayerShot> shots, int start, int count, uint sampleMillis, bool shell)
        { throw new NotSupportedException(); }

        internal static void TestRemoteShotEndBatch()
        {
            byte[] header = new byte[PlayerShotHeaderSize];
            for (int index = 0; index < header.Length; index++) header[index] = (byte)(0x20 + index);
            var entries = new List<PlayerShotProductionEntry> {
                new PlayerShotProductionEntry { endHeader = header, id = 0xFEDCBA98U },
                new PlayerShotProductionEntry { id = uint.MaxValue },
                new PlayerShotProductionEntry { id = 0x80000001U }
            };
            byte[] expected = { 0x98, 0xBA, 0xDC, 0xFE, 0xFF, 0xFF, 0xFF, 0xFF, 1, 0, 0, 0x80 };
            var plugin = new EtgMultiplayerPlugin();
            foreach (bool supportsShell in new[] { false, true })
            {
                byte[] packet = plugin.BuildPlayerShotProductionBatch(entries, true, supportsShell);
                D17HotPaths2106Tests.Check(packet.Length == PlayerShotHeaderSize + expected.Length, "end/length");
                bool headerMatches = true;
                for (int index = 0; index < header.Length; index++)
                    headerMatches &= packet[index] == (index == 4 ? MsgPlayerShotEnds : index == 6 ? entries.Count : header[index]);
                D17HotPaths2106Tests.Check(headerMatches, "end/header-preserved-except-type-and-count");
                bool payloadMatches = true;
                for (int index = 0; index < expected.Length; index++)
                    payloadMatches &= packet[PlayerShotHeaderSize + index] == expected[index];
                D17HotPaths2106Tests.Check(payloadMatches, "end/unsigned-ids-little-endian-in-order");
            }
            D17HotPaths2106Tests.Check(header[4] == 0x24 && header[6] == 0x26, "end/input-header-not-mutated");

            while (entries.Count < 48) entries.Add(entries[entries.Count - 1]);
            AppDomain.MonitoringIsEnabled = true;
            byte[] warm = plugin.BuildPlayerShotProductionBatch(entries, true, false);
            long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            const int batches = 4096;
            int bytesWritten = 0;
            for (int batch = 0; batch < batches; batch++)
                bytesWritten += plugin.BuildPlayerShotProductionBatch(entries, true, false).Length;
            long allocated = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before;
            D17HotPaths2106Tests.Check(bytesWritten == batches * warm.Length && allocated >= bytesWritten
                && allocated <= bytesWritten + 64L * batches, "end/no-per-id-temporary-arrays");
            Console.WriteLine("D17_END_BATCHES count=" + batches + " idsPerBatch=" + entries.Count
                + " outputBytes=" + bytesWritten + " allocatedBytes=" + allocated);
        }
    }

    internal static class D17HotPaths2106Tests
    {
        private static readonly Guid Incarnation = Guid.NewGuid();
        private static int checks, failures;

        internal static void Check(bool passed, string name)
        {
            checks++;
            if (passed) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        private static TransactionKey Key(ulong id)
        {
            return new TransactionKey(Guid.Empty, Incarnation, TransactionDomains.Blank, id);
        }

        private static void TestBackoff()
        {
            var sender = new ReliableTransactionSender();
            var due = new ulong[1];
            ulong seq = sender.Enqueue(Key(1), 12U, 10f);
            sender.MarkSent(seq);
            float[] deadlines = { 10.5f, 11.5f, 13.5f, 17.5f, 25.5f, 41.5f, 57.5f };
            foreach (float now in deadlines)
            {
                Check(sender.RetransmitsDue(now - 0.125f, 0.5f, due, 1) == 0, "retry/not-early/" + now);
                Check(sender.RetransmitsDue(now, 0.5f, due, 1) == 1 && due[0] == seq, "retry/deadline/" + now);
                Check(sender.RetransmitsDue(now, 0.5f, due, 1) == 0, "retry/no-same-tick-retry/" + now);
                sender.MarkSent(due[0]);
            }
            Check(sender.RetransmitCount == deadlines.Length, "retry/actual-send-counter");
            Check(sender.RetransmitsDue(200f, 0.5f, due, 1) == 1, "retry/long-stall-one-attempt");
            Check(sender.RetransmitsDue(215.875f, 0.5f, due, 1) == 0, "retry/stall-does-not-catch-up");
            Check(sender.RetransmitsDue(216f, 0.5f, due, 1) == 1, "retry/resumes-from-actual-schedule");
        }

        private static void TestBudgetAndAcks()
        {
            var sender = new ReliableTransactionSender();
            var due = new ulong[1];
            const ulong high = (1UL << 53) + 1UL;
            typeof(ReliableTransactionSender).GetField("nextSeq", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(sender, high);
            ulong first = sender.Enqueue(Key(1), 0xAAU, 0f);
            ulong second = sender.Enqueue(Key(2), 0xBBU, 0f);
            Check(sender.RetransmitsDue(1f, 1f, new ulong[0], 5) == 0, "budget/no-output-capacity");
            Check(sender.RetransmitsDue(1f, 1f, due, 0) == 0, "budget/zero-max");
            Check(sender.RetransmitsDue(1f, 1f, due, 5) == 1 && due[0] == first && first == high,
                "budget/one-written-exact-ulong");
            Check(sender.RetransmitsDue(1f, 1f, due, 5) == 1 && due[0] == second && second == high + 1UL,
                "budget/unscheduled-entry-remains-due");
            Check(sender.Enqueue(Key(2), 0xBBU, 2f) == second, "ack/re-enqueue-keeps-sequence-before-terminal");
            sender.Acknowledge(first, TxnState.Accepted);
            sender.Acknowledge(second, TxnState.Executing);
            Check(sender.RetransmitsDue(100f, 1f, due, 5) == 0 && sender.OutboxCount == 2,
                "ack/accepted-and-executing-stay-in-outbox-but-stop-retries");
            sender.Acknowledge(first, TxnState.Executed);
            sender.Acknowledge(second, TxnState.Aborted);
            Check(sender.OutboxCount == 0 && sender.AckedCount == 2 && !sender.Contains(Key(1)) && !sender.Contains(Key(2)),
                "ack/terminal-releases-key-and-entry");
            ulong fresh = sender.Enqueue(Key(1), 0xCCU, 100f);
            Check(fresh == high + 2UL && sender.RetransmitsDue(101f, 1f, due, 1) == 1 && due[0] == fresh,
                "ack/fresh-sequence-starts-with-base-timeout");
        }

        private static void TestBurst()
        {
            const int entries = 256;
            var due = new ulong[17];
            var sender = new ReliableTransactionSender();
            for (ulong id = 1; id <= entries; id++) sender.Enqueue(Key(id), 1U, 0f);
            int total = 0;
            foreach (float now in new[] { 1f, 3f, 7f })
            {
                int next = 1;
                while (next <= entries)
                {
                    int count = sender.RetransmitsDue(now, 1f, due, 32);
                    int expected = Math.Min(due.Length, entries - next + 1);
                    Check(count == expected, "burst/count/" + now + "/" + next);
                    for (int index = 0; index < count; index++)
                        Check(due[index] == (ulong)(next + index), "burst/order/" + now + "/" + (next + index));
                    total += count;
                    next += expected;
                }
                Check(sender.RetransmitsDue(now, 1f, due, 32) == 0, "burst/no-retry-storm/" + now);
            }
            Console.WriteLine("D17_RETRY_BURST entries=" + entries + " rounds=3 scheduled=" + total + " outputSlots=" + due.Length);
        }

        public static int Main()
        {
            EtgMultiplayerPlugin.TestRemoteShotEndBatch();
            TestBackoff();
            TestBudgetAndAcks();
            TestBurst();
            Console.WriteLine("D17_CHECKS " + checks + " FAILURES " + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
