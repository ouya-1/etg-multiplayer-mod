using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient = true, sessionStarted = true;
        private int myFloor = 2, hostFloorCounter = 2;
        private readonly Guid wireSessionId = Guid.NewGuid();
        private readonly ReliableStreamRegistry blankStreams = new ReliableStreamRegistry();
        private readonly List<uint> applied = new List<uint>();
        private Guid CurrentBranchId() { return wireSessionId; }
        private void ParseDeathRecords(byte[] packet) { applied.Add(DeathStreamWire.ReadStreamSeq(packet)); }
        private void Offer(uint sequence) { OfferDeathPacketToStream(DeathStreamWire.DeathPacketForTest(sequence, 1)); }
        private static int failures;
        private static void Check(string name, bool passed)
        {
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
            if (!passed) failures++;
        }
        public static int Main()
        {
            UnityEngine.Time.unscaledTime = 0f;
            EtgMultiplayerPlugin ordered = new EtgMultiplayerPlugin();
            ordered.Offer(2);
            Check("first-two-held", ordered.applied.Count == 0 && ordered.nextDeathConsume == 1);
            ordered.Offer(1);
            Check("late-one-consumes-in-order", ordered.applied.Count == 2 && ordered.applied[0] == 1 && ordered.applied[1] == 2);
            ordered.Offer(2);
            Check("duplicate-stays-once", ordered.applied.Count == 2 && ordered.deathStreamDuplicates == 1);

            EtgMultiplayerPlugin missing = new EtgMultiplayerPlugin();
            missing.Offer(10);
            missing.TickDeathStreamGap(0f);
            UnityEngine.Time.unscaledTime = 3f;
            missing.TickDeathStreamGap(0f);
            Check("low-sequence-grace", missing.applied.Count == 0 && missing.nextDeathConsume == 1);
            UnityEngine.Time.unscaledTime = 3.01f;
            missing.TickDeathStreamGap(0f);
            Check("low-sequence-grace-expires", missing.applied.Count == 1 && missing.applied[0] == 10 && missing.nextDeathConsume == 11);

            UnityEngine.Time.unscaledTime = 10f;
            EtgMultiplayerPlugin joined = new EtgMultiplayerPlugin();
            joined.Offer(500);
            joined.Offer(400);
            joined.TickDeathStreamGap(0f);
            Check("need-baseline-untracked", joined.DeathStreamReceiver().TrackedCount == 0 && joined.deathStreamMinObservedSeq == 400);
            UnityEngine.Time.unscaledTime = 12.99f;
            joined.TickDeathStreamGap(0f);
            Check("need-baseline-grace", joined.nextDeathConsume == 1);
            UnityEngine.Time.unscaledTime = 13.01f;
            joined.TickDeathStreamGap(0f);
            Check("need-baseline-independent-timer", joined.nextDeathConsume == 401 && joined.deathAckDirty && joined.applied.Count == 1);
            joined.Offer(400);
            Check("need-baseline-retry-progresses", joined.applied.Count == 1 && joined.applied[0] == 400);

            UnityEngine.Time.unscaledTime = 20f;
            EtgMultiplayerPlugin held = new EtgMultiplayerPlugin();
            held.Offer(500);
            held.Offer(2);
            held.TickDeathStreamGap(0f);
            UnityEngine.Time.unscaledTime = 23.01f;
            held.TickDeathStreamGap(0f);
            Check("baseline-preserves-admitted-low-sequence", held.applied.Count == 1 && held.applied[0] == 2 && held.nextDeathConsume == 3);
            held.sessionStarted = false;
            held.TickDeathStreamGap(0f);
            Check("stopped-session-clears-baseline-clock", held.deathStreamBaselineSince < 0 && held.deathStreamMinObservedSeq == 0);
            UnityEngine.Time.unscaledTime = 30f;
            EtgMultiplayerPlugin separated = new EtgMultiplayerPlugin();
            separated.Offer(2);
            separated.TickDeathStreamGap(0f);
            UnityEngine.Time.unscaledTime = 33.01f;
            separated.Offer(4);
            separated.TickDeathStreamGap(0f);
            Check("later-gap-has-its-own-grace", separated.nextDeathConsume == 3 && separated.applied.Count == 1);
            separated.Offer(3);
            Check("second-gap-redelivers-in-order", separated.nextDeathConsume == 5 && separated.applied[1] == 3);

            UnityEngine.Time.unscaledTime = 40f;
            EtgMultiplayerPlugin advancing = new EtgMultiplayerPlugin();
            advancing.Offer(257);
            UnityEngine.Time.unscaledTime = 43.01f;
            advancing.Offer(1);
            advancing.TickDeathStreamGap(0f);
            Check("redelivery-progress-renews-baseline-grace", advancing.nextDeathConsume == 2);
            Check("in-window-baseline-reenters-normal-order", advancing.deathStreamBaselineSince < 0f
                && advancing.deathStreamBaselinePacket == null && advancing.DeathStreamReceiver().TrackedCount == 1);
            Console.WriteLine("H3-DEATH failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
