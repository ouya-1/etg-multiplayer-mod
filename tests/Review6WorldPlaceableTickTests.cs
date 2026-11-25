using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class Review6WorldPlaceableTickResult
    {
        public int Checks;
        public long EmptyAllocatedBytes;
        public long SleepingAllocatedBytes;
        public long SuppressedAllocatedBytes;
    }

    public partial class EtgMultiplayerPlugin
    {
        private static long MeasureReview6PlaceableTick(EtgMultiplayerPlugin plugin)
        {
            for (int iteration = 0; iteration < 256; iteration++) plugin.TickRoomChallengePlaceables();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int iteration = 0; iteration < 4096; iteration++) plugin.TickRoomChallengePlaceables();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        private static ChallengePlaceable AddReview6Placeable(EtgMultiplayerPlugin plugin, uint id,
            float publishAt, bool trap)
        {
            GameObject instance = new GameObject();
            instance.transform.position = new Vector3(20f + id, 31f, 2f);
            ChallengePlaceable item = new ChallengePlaceable {
                Instance = instance, Record = CreateRecord(id, 20, 1, 2, 3), PublishAt = publishAt };
            if (trap) item.Trap = instance.AddComponent(new BasicTrapController());
            plugin.challengePlaceables.Add(id, item);
            return item;
        }

        private static List<ChallengePlaceableWire.Record> ReadReview6PlaceablePackets(EtgMultiplayerPlugin plugin)
        {
            List<ChallengePlaceableWire.Record> records = new List<ChallengePlaceableWire.Record>();
            foreach (byte[] packet in plugin.broadcastPackets)
            {
                Check(ChallengePlaceableWire.Valid(packet, ProtocolRevision), "tick emits a valid wire packet");
                for (int index = 0; index < packet[6]; index++) records.Add(ChallengePlaceableWire.Read(packet, index));
            }
            return records;
        }

        private static void TestReview6DuePlaceables()
        {
            ResetHarness();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { sessionStarted = true };
            ChallengePlaceable sleeping = AddReview6Placeable(host, 1, 20f, false);
            ChallengePlaceable due = AddReview6Placeable(host, 2, 0f, true);
            due.Trap.state = TrapState.Active;
            ChallengeTrapStateTimer.SetValue(due.Trap, 1.25f);
            ChallengeTrapTriggerTimer.SetValue(due.Trap, 2.5f);
            ChallengeTrapDisabledTimer.SetValue(due.Trap, 0.5f);
            Time.unscaledTime = 10f;
            host.TickRoomChallengePlaceables();
            List<ChallengePlaceableWire.Record> records = ReadReview6PlaceablePackets(host);
            Check(records.Count == 1 && records[0].Id == 2, "only the due trap is transmitted");
            Check(records[0].X == 22f && records[0].Y == 31f && records[0].Z == 2f,
                "due trap transmits its sampled position");
            Check(records[0].Phase == (byte)TrapState.Active && records[0].StateTimer == 1.25f
                && records[0].TriggerTimer == 2.5f && records[0].DisabledTimer == 0.5f,
                "due trap transmits the live phase and all three timers");
            Check(sleeping.PublishAt == 20f && due.PublishAt == 10f + 0.05f,
                "future record keeps its deadline and active trap keeps its cadence");
            Check(host.challengePlaceableSequence == 1, "one due batch advances the sequence once");
            host.TickRoomChallengePlaceables();
            Check(host.broadcastPackets.Count == 1 && host.challengePlaceableSequence == 1,
                "an immediate second tick sends nothing and preserves the sequence");

            host.broadcastPackets.Clear();
            due.Trap.triggerMethod = BasicTrapController.TriggerMethod.Script;
            Time.unscaledTime = due.PublishAt;
            host.TickRoomChallengePlaceables();
            records = ReadReview6PlaceablePackets(host);
            Check(records.Count == 1 && (records[0].Flags & ChallengePlaceableWire.Stopped) != 0,
                "stopped trap state is still transmitted");
            Check(due.PublishAt == Time.unscaledTime + 0.75f, "stopped trap keeps its repeat cadence");
        }

        private static void TestReview6TerminalAndFragmentedPlaceables()
        {
            ResetHarness();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { sessionStarted = true };
            int dueCount = ChallengePlaceableWire.MaxRecords + 2;
            for (int index = 0; index < dueCount; index++)
                AddReview6Placeable(host, (uint)(index + 1), 0f, false);
            ChallengePlaceable gone = host.challengePlaceables[1];
            gone.Instance = null;
            ChallengePlaceable broken = host.challengePlaceables[2];
            broken.Minor = broken.Instance.AddComponent(new MinorBreakable());
            broken.Minor.Break();
            Time.unscaledTime = 4f;
            host.TickRoomChallengePlaceables();
            List<ChallengePlaceableWire.Record> records = ReadReview6PlaceablePackets(host);
            Check(host.broadcastPackets.Count == 2 && host.broadcastPackets[0][6] == ChallengePlaceableWire.MaxRecords
                && host.broadcastPackets[1][6] == 2, "due records retain wire fragmentation limits");
            Check(BitConverter.ToUInt32(host.broadcastPackets[0], 8) == 1
                && BitConverter.ToUInt32(host.broadcastPackets[1], 8) == 2,
                "each fragment advances the sequence once");
            HashSet<uint> sent = new HashSet<uint>();
            foreach (ChallengePlaceableWire.Record record in records)
            {
                Check(sent.Add(record.Id), "a due record occurs in exactly one fragment");
                Check(host.challengePlaceables[record.Id].PublishAt == 4.75f,
                    "non-trap records retain their repeat deadline");
            }
            Check(sent.Count == dueCount, "all due records reach a packet");
            Check((records.Find(record => record.Id == 1).Flags & ChallengePlaceableWire.Gone) != 0,
                "destroyed object still transmits its terminal state");
            Check((records.Find(record => record.Id == 2).Flags & ChallengePlaceableWire.Broken) != 0,
                "broken object still transmits its terminal state");
        }

        public static Review6WorldPlaceableTickResult RunReview6WorldPlaceableTickTests()
        {
            ResetHarness();
            int startingChecks = checks;
            Review6WorldPlaceableTickResult result = new Review6WorldPlaceableTickResult();
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { sessionStarted = true };
            result.EmptyAllocatedBytes = MeasureReview6PlaceableTick(host);
            Check(result.EmptyAllocatedBytes == 0, "empty host tick allocates no per-call records list");
            Check(host.broadcastPackets.Count == 0 && host.challengePlaceableSequence == 0,
                "empty host tick neither transmits nor advances the sequence");

            ChallengePlaceable sleeping = AddReview6Placeable(host, 1, 5f, true);
            Time.unscaledTime = 4f;
            sleeping.Instance.transform.position = new Vector3(99f, 88f, 7f);
            result.SleepingAllocatedBytes = MeasureReview6PlaceableTick(host);
            Check(result.SleepingAllocatedBytes == 0, "all-not-due host tick allocates no per-call records list");
            Check(sleeping.PublishAt == 5f && sleeping.Record.X == 2.25f,
                "not-due tick neither reschedules nor samples the record");
            Check(host.broadcastPackets.Count == 0 && host.challengePlaceableSequence == 0,
                "not-due host tick neither transmits nor advances the sequence");

            host.IsClient = true;
            Time.unscaledTime = 6f;
            result.SuppressedAllocatedBytes = MeasureReview6PlaceableTick(host);
            Check(result.SuppressedAllocatedBytes == 0 && sleeping.PublishAt == 5f
                && host.broadcastPackets.Count == 0, "client keeps the original host-only dispatch boundary");
            host.IsClient = false;
            host.sessionStarted = false;
            host.TickRoomChallengePlaceables();
            Check(sleeping.PublishAt == 5f && host.broadcastPackets.Count == 0,
                "no-session tick leaves due records untouched");

            TestReview6DuePlaceables();
            TestReview6TerminalAndFragmentedPlaceables();
            result.Checks = checks - startingChecks;
            return result;
        }
    }
}
