using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static partial class AudioCaptureTests
{
    // Recovery contract under test, in one place:
    //  * A legal acknowledged frame is retried locally (the reliable layer never retransmits an
    //    acknowledged frame), first in place for a bounded number of attempts - the published
    //    "a transient native failure keeps the head" contract - and then in a bounded
    //    per-emitter hold that keeps that emitter's own order, including the end of its lease.
    //  * Other emitters keep flowing while one is held, and a full hold is real backpressure
    //    (the frame stays in the inbox) rather than a silent drop.
    //  * Dropping is reserved for a frame that can no longer be applied at all: its playback
    //    scope is gone, its wire identity no longer matches, or it is not a legal frame.
    //  * Once PostEvent has been entered its outcome is indeterminate and is never replayed.
    private static int Held(EtgMultiplayer.EtgMultiplayerPlugin p)
    { return (int)Get(p, "authoredAudioPlaybackHeld"); }
    private static int HeldLeases(EtgMultiplayer.EtgMultiplayerPlugin p)
    { return (int)Member(Get(p, "authoredAudioPlaybackHold"), "Count"); }
    private static byte[] Frame(byte[] packet, byte kind, ulong lease, ulong sequence, float x)
    {
        byte[] value = Changed(Changed(Changed(packet, 24, BitConverter.GetBytes(sequence)),
            48, BitConverter.GetBytes(lease)), 68, BitConverter.GetBytes(x));
        value[8] = kind;
        return value;
    }
    private static void Pumps(EtgMultiplayer.EtgMultiplayerPlugin c, int count, float from)
    {
        float now = from;
        for (int i = 0; i < count; i++) { now += 0.1f; Pump(c, now); }
    }
    private static void SaturatePlaybackTable(EtgMultiplayer.EtgMultiplayerPlugin c, byte[] packet)
    {
        for (ulong lease = 1; lease <= 128; lease++)
        {
            Feed(c, Frame(packet, 1, lease, lease, 0f));
            Pump(c, 1f + lease * 0.1f);
        }
    }
    // Position keeps failing for this emitter only, until the flag is cleared.
    private static void PoisonPosition(bool[] poison) { PoisonPositionByX(poison, 5f); }
    private static void PoisonPositionByX(bool[] poison, float x)
    {
        AkSoundEngine.onPosition = delegate {
            float[] call = AkSoundEngine.positions[AkSoundEngine.positions.Count - 1];
            AkSoundEngine.positionResult = (poison[0] && call[0] == x) ? AKRESULT.AK_Fail : AKRESULT.AK_Success;
        };
    }
    private static void PoisonRegister(bool[] poison)
    {
        AkSoundEngine.onRegister = delegate {
            if (poison[0]) throw new InvalidOperationException("i13 register failure");
        };
    }
    // Posts bound to the second lease's own emitter object: the emitter name carries the lease
    // number, so a failed placement attempt (which never reaches PostEvent) cannot count here.
    private static int SecondLeasePosts(List<UnityEngine.GameObject> posts)
    {
        int count = 0;
        foreach (UnityEngine.GameObject emitter in posts)
            if (emitter != null && emitter.name.EndsWith("_2")) count++;
        return count;
    }
    // A minimal hold entry for the in-memory probe: only the emitter lease and the sequence are
    // read back from it, so the probe never needs a real wire frame.
    private static byte[] HeldFrame(ulong lease, ulong sequence)
    {
        byte[] packet = new byte[80];
        BitConverter.GetBytes(lease).CopyTo(packet, 48);
        BitConverter.GetBytes(sequence).CopyTo(packet, 24);
        return packet;
    }

    private static void RunRecoveryCases()
    {
        Test("playback-table-saturates-with-live-emitters", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            SaturatePlaybackTable(c, packet);
            Require(AkSoundEngine.calls == 128 && Inbox(c) == 0 && LiveEmitters(c) == 128);
            Require(Held(c) == 0 && HeldLeases(c) == 0);
        });
        Test("playback-capacity-refusal-backpressures-without-evicting", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            SaturatePlaybackTable(c, packet);
            Feed(c, Frame(packet, 1, 129, 129, 0f)); Pumps(c, 2, 20f);
            Require(Inbox(c) == 1 && AkSoundEngine.calls == 128 && LiveEmitters(c) == 128);
            Require(AkSoundEngine.stopped.Count == 0 && AkSoundEngine.unregistered.Count == 0);
        });
        Test("playback-capacity-refusal-recovers-when-a-slot-returns", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            SaturatePlaybackTable(c, packet);
            Feed(c, Frame(packet, 1, 129, 129, 0f)); Pumps(c, 2, 20f);
            Require(Inbox(c) == 1);
            // The lease end of another emitter is not held, so it still returns a slot.
            Feed(c, Frame(packet, 4, 1, 130, 0f)); Pumps(c, 40, 22f);
            Require(AkSoundEngine.stopped.Count == 1 && AkSoundEngine.unregistered.Count == 1);
            // The refused event was held, not lost: it plays once the slot is back.
            Require(AkSoundEngine.calls == 129 && LiveEmitters(c) == 128);
            Require(Inbox(c) == 0 && Held(c) == 0 && HeldLeases(c) == 0);
        });
        Test("playback-held-event-plays-once-after-long-transient", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] poison = { true }; PoisonPosition(poison);
            Feed(c, Frame(packet, 1, 1, 1, 5f)); Feed(c, Frame(packet, 1, 2, 2, 7f));
            Pumps(c, 2, 2f);
            Require(Inbox(c) == 2 && AkSoundEngine.calls == 0 && AkSoundEngine.registered.Count == 1);
            // Far more than the in-place budget: the refused event is held, the healthy one plays.
            Pumps(c, 20, 3f);
            Require(AkSoundEngine.calls == 1 && Held(c) == 1 && HeldLeases(c) == 1);
            Require(Inbox(c) == 0);
            // Recovery: the held event is still the legal one, so it is placed and posted once.
            poison[0] = false; Pumps(c, 4, 6f);
            Require(AkSoundEngine.calls == 2 && Held(c) == 0 && Inbox(c) == 0);
            Require(AkSoundEngine.positions[AkSoundEngine.positions.Count - 1][0] == 5f);
            Pumps(c, 5, 8f); Require(AkSoundEngine.calls == 2);
        });
        Test("playback-held-order-preserved-per-emitter", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] poison = { true }; PoisonPosition(poison);
            Feed(c, Frame(packet, 1, 1, 1, 5f)); Feed(c, Frame(packet, 3, 1, 2, 7f));
            Pumps(c, 20, 2f);
            Require(Held(c) == 2 && HeldLeases(c) == 1 && AkSoundEngine.calls == 0);
            poison[0] = false; Pumps(c, 4, 6f);
            Require(Held(c) == 0 && Inbox(c) == 0 && AkSoundEngine.calls == 1);
            int last = AkSoundEngine.positions.Count - 1;
            Require(AkSoundEngine.positions[last - 1][0] == 5f && AkSoundEngine.positions[last][0] == 7f);
        });
        Test("playback-held-end-waits-for-its-own-emitter", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] poison = { true }; PoisonPosition(poison);
            var order = new List<string>();
            AkSoundEngine.during = delegate { order.Add("post"); };
            AkSoundEngine.onStop = delegate { order.Add("stop"); };
            AkSoundEngine.onUnregister = delegate { order.Add("unregister"); };
            Feed(c, Frame(packet, 1, 1, 1, 5f)); Pumps(c, 20, 2f);
            Require(Held(c) == 1 && AkSoundEngine.calls == 0);
            // The end of this lease may not overtake the held audio of the same emitter.
            Feed(c, Frame(packet, 4, 1, 2, 5f)); Pumps(c, 5, 5f);
            Require(Held(c) == 2 && HeldLeases(c) == 1);
            Require(AkSoundEngine.calls == 0 && AkSoundEngine.stopped.Count == 0 && order.Count == 0);
            poison[0] = false; Pumps(c, 4, 7f);
            Require(AkSoundEngine.calls == 1 && AkSoundEngine.stopped.Count == 1);
            Require(AkSoundEngine.unregistered.Count == 1 && LiveEmitters(c) == 0);
            Require(Held(c) == 0 && Inbox(c) == 0);
            Require(order.Count == 3 && order[0] == "post" && order[1] == "stop" && order[2] == "unregister");
        });
        Test("playback-unheld-end-applies-without-waiting", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            Feed(c, Frame(packet, 1, 1, 1, 7f)); Feed(c, Frame(packet, 4, 1, 2, 7f));
            Pump(c, 2f);
            Require(AkSoundEngine.calls == 1 && AkSoundEngine.stopped.Count == 1);
            Require(AkSoundEngine.unregistered.Count == 1 && LiveEmitters(c) == 0 && Held(c) == 0);
        });
        Test("playback-held-register-exception-budget-counts-once", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] poison = { true }; PoisonRegister(poison);
            Feed(c, Frame(packet, 1, 1, 1, 5f));
            // Exactly the in-place budget keeps the head, and the next attempt holds it.
            Pumps(c, 16, 2f); Require(Inbox(c) == 1 && Held(c) == 0);
            Pump(c, 4f); Require(Inbox(c) == 0 && Held(c) == 1 && HeldLeases(c) == 1);
            poison[0] = false; Pumps(c, 3, 5f);
            Require(AkSoundEngine.calls == 1 && Held(c) == 0 && Inbox(c) == 0);
        });
        Test("playback-hold-full-applies-real-backpressure", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] poison = { true }; PoisonPositionByX(poison, 1f);
            for (ulong lease = 1; lease <= 64; lease++)
            {
                Feed(c, Frame(packet, 1, lease, lease, 1f));
                Pumps(c, 17, 1f + lease);
            }
            Require(Held(c) == 64 && HeldLeases(c) == 64 && Inbox(c) == 0);
            // A healthy emitter behind the full hold still progresses: the hold is per lease.
            Feed(c, Frame(packet, 1, 65, 65, 2f)); Pumps(c, 20, 70f);
            Require(AkSoundEngine.calls == 1 && Inbox(c) == 0 && Held(c) == 64);
            // Real recovery: the held frames then drain and play exactly once, healthy one included.
            poison[0] = false; Pumps(c, 30, 90f);
            Require(Held(c) == 0 && HeldLeases(c) == 0 && Inbox(c) == 0);
            Require(AkSoundEngine.calls == 65);
            Pumps(c, 5, 140f); Require(AkSoundEngine.calls == 65);
        });
        Test("playback-held-cleared-on-stream-rebind", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] poison = { true }; PoisonRegister(poison);
            Feed(c, Frame(packet, 1, 1, 1, 5f)); Pumps(c, 17, 2f);
            Require(Held(c) == 1 && Inbox(c) == 0);
            Invoke(c, "ClearAuthoredAudioPlayback");
            Require(Held(c) == 0 && HeldLeases(c) == 0 && (int)Get(c, "authoredAudioPlaybackRetryCount") == 0);
            // Negative control: the old held frame is never replayed into the rebound stream.
            poison[0] = false; Pumps(c, 5, 5f);
            Require(AkSoundEngine.calls == 0 && LiveEmitters(c) == 0 && Inbox(c) == 0);
            Feed(c, Frame(packet, 1, 2, 2, 7f)); Pump(c, 7f);
            Require(AkSoundEngine.calls == 1 && LiveEmitters(c) == 1);
        });
        Test("playback-retry-budget-resets-on-stream-rebind", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] poison = { true }; PoisonRegister(poison);
            Set(c, "authoredAudioPlaybackRetrySequence", 999UL);
            Set(c, "authoredAudioPlaybackRetryCount", 64);
            Invoke(c, "ClearAuthoredAudioPlayback");
            Require((int)Get(c, "authoredAudioPlaybackRetryCount") == 0);
            // The stale counter must not shorten the new stream's in-place budget.
            Feed(c, Frame(packet, 1, 1, 1, 5f)); Pumps(c, 16, 2f);
            Require(Inbox(c) == 1 && Held(c) == 0);
            Pump(c, 4f); Require(Inbox(c) == 0 && Held(c) == 1);
            poison[0] = false; Pumps(c, 3, 5f);
            Require(AkSoundEngine.calls == 1 && Held(c) == 0);
        });
        Test("playback-held-post-entered-is-never-replayed", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] poison = { true }; PoisonPosition(poison);
            Feed(c, Frame(packet, 1, 1, 1, 5f)); Pumps(c, 17, 2f);
            Require(Held(c) == 1 && AkSoundEngine.calls == 0);
            poison[0] = false;
            AkSoundEngine.during = delegate { throw new InvalidOperationException("i13 post failure"); };
            Pumps(c, 3, 6f);
            // PostEvent was entered exactly once and the indeterminate frame is not held again.
            Require(AkSoundEngine.calls == 1 && Held(c) == 0 && Inbox(c) == 0);
            Pumps(c, 5, 9f); Require(AkSoundEngine.calls == 1 && Held(c) == 0);
        });
        Test("playback-held-position-and-end-order-after-register-failure", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] poison = { true }; PoisonRegister(poison);
            var order = new List<string>();
            AkSoundEngine.onPosition = delegate { order.Add("position"); };
            AkSoundEngine.during = delegate { order.Add("post"); };
            AkSoundEngine.onStop = delegate { order.Add("stop"); };
            AkSoundEngine.onUnregister = delegate { order.Add("unregister"); };
            Feed(c, Frame(packet, 1, 1, 1, 5f));
            Feed(c, Frame(packet, 3, 1, 2, 7f));
            Feed(c, Frame(packet, 4, 1, 3, 5f));
            Pumps(c, 20, 2f);
            // The event that exhausted its attempts is held; the rest of its own lease waits
            // behind it, and the end of that lease does not delete the audio that never played.
            Require(Held(c) == 3 && HeldLeases(c) == 1 && Inbox(c) == 0);
            Require(AkSoundEngine.calls == 0 && AkSoundEngine.stopped.Count == 0);
            Require(order.IndexOf("post") < 0 && order.IndexOf("stop") < 0);
            order.Clear(); AkSoundEngine.positions.Clear();
            poison[0] = false; Pumps(c, 4, 6f);
            Require(AkSoundEngine.calls == 1 && Held(c) == 0 && Inbox(c) == 0 && LiveEmitters(c) == 0);
            Require(AkSoundEngine.stopped.Count == 1);
            Require(order.Count == 5 && order[0] == "position" && order[1] == "post"
                && order[2] == "position" && order[3] == "stop" && order[4] == "unregister");
            int last = AkSoundEngine.positions.Count - 1;
            Require(AkSoundEngine.positions[last - 1][0] == 5f && AkSoundEngine.positions[last][0] == 7f);
        });
        Test("playback-held-exception-before-post-keeps-frame", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] poison = { true }; PoisonPosition(poison);
            Feed(c, Frame(packet, 1, 1, 1, 5f)); Pumps(c, 17, 2f);
            Require(Held(c) == 1 && AkSoundEngine.calls == 0);
            AkSoundEngine.onPosition = delegate { throw new InvalidOperationException("i13 position throw"); };
            Pump(c, 5f);
            // A held retry that throws before PostEvent keeps its place instead of being lost.
            Require(Held(c) == 1 && AkSoundEngine.calls == 0 && Inbox(c) == 0);
            AkSoundEngine.onPosition = null; AkSoundEngine.positionResult = AKRESULT.AK_Success;
            Pumps(c, 3, 6f);
            Require(AkSoundEngine.calls == 1 && Held(c) == 0 && Inbox(c) == 0);
            Pumps(c, 3, 8f); Require(AkSoundEngine.calls == 1);
        });
        // The wire control: real delivery and acknowledgement path only, no synthetic packets.
        Test("playback-wire-inbox-saturation-backpressures-and-recovers-without-loss", delegate {
            AkSoundEngine.ResetPlaybackFixture();
            var h = New(); h.FixturePeer(1, false); var c = Client(); Open(h, c);
            var a = AudioOwner(h);
            int sent = 0, acks = 0;
            // Native calls must run with the host pinned as the ambient instance: Feed/Ack below
            // pin their own side, and an unpinned Play would be seen as a client-side call.
            Action play = delegate { EtgMultiplayer.EtgMultiplayerPlugin.Instance = h; Play(a, 3); };
            Action drain = delegate {
                while (sent < h.fixtureSent.Count) { Feed(c, h.fixtureSent[sent]); sent++; }
                while (c.fixtureSent.Count > 0) { Ack(h, c.fixtureSent[0], 1); c.fixtureSent.RemoveAt(0); acks++; }
            };
            float now = 1f;
            // The client refuses every placement, so its playback holds what it receives and
            // acknowledges on receipt exactly as the reliable layer does.
            AkSoundEngine.positionResult = AKRESULT.AK_Fail;
            for (int i = 0; i < 64; i++) { play(); now += 0.1f; Pump(h, now); drain(); }
            Pumps(c, 20, now); now += 3f;
            Console.WriteLine("WIRE_STATE wire-fill held=" + Held(c) + " inbox=" + Inbox(c) + " sent=" + sent
                + " acks=" + acks + " outbox=" + Outbox(h, 1));
            Require(Held(c) == 64 && Inbox(c) == 0);
            // Keep delivering over the real path: the full hold parks every further frame in the
            // inbox instead of dropping it.
            int guard = 0;
            while (Inbox(c) < 1024 && guard < 1400) { guard++; play(); now += 0.1f; Pump(h, now); drain(); }
            Console.WriteLine("WIRE_STATE wire-saturated guard=" + guard + " held=" + Held(c) + " inbox=" + Inbox(c)
                + " sent=" + sent + " acks=" + acks + " outbox=" + Outbox(h, 1));
            Require(Inbox(c) == 1024 && Held(c) == 64);
            // The receive path is saturated now: it refuses without acknowledging, so the host's
            // window stops advancing. That is the backpressure, not a flag and not a drop.
            int acksAtSaturation = acks;
            long observedAtBlock = Convert.ToInt64(Get(h, "authoredAudioObserved"));
            long refusedAtBlock = Convert.ToInt64(Get(h, "authoredAudioRefused"));
            long inboundAtBlock = Convert.ToInt64(Member(Sender(h), "nextSequence"));
            long hookAtBlock = Convert.ToInt64(Get(h, "authoredAudioSequence"));
            int callsAtBlock = AkSoundEngine.calls;
            for (int i = 0; i < 64; i++) { play(); now += 0.1f; Pump(h, now); drain(); }
            int outboxBlocked = Outbox(h, 1);
            long observed = Convert.ToInt64(Get(h, "authoredAudioObserved")) - observedAtBlock;
            long refused = Convert.ToInt64(Get(h, "authoredAudioRefused")) - refusedAtBlock;
            long records = Convert.ToInt64(Member(Sender(h), "nextSequence")) - inboundAtBlock;
            Console.WriteLine("WIRE_STATE blocked inbox=" + Inbox(c) + " held=" + Held(c)
                + " acks=" + acks + " acksAtSat=" + acksAtSaturation + " outbox=" + outboxBlocked
                + " journal=" + (int)Member(Get(h, "authoredAudioJournal"), "Count") + " sent=" + sent
                + " hooks+" + (Convert.ToInt64(Get(h, "authoredAudioSequence")) - hookAtBlock)
                + " nativeCalls+" + (AkSoundEngine.calls - callsAtBlock)
                + " observed+" + observed + " refused+" + refused + " records+" + records
                + " capRefusals=" + Member(Get(h, "authoredAudioJournal"), "CapacityRefusals"));
            // Hold the host still: the blocked window must not advance while the client is saturated.
            for (int i = 0; i < 6; i++) { Pump(h, now + 10f + i); drain(); }
            Console.WriteLine("WIRE_STATE wire-window-frozen outbox=" + Outbox(h, 1) + " outboxBlocked=" + outboxBlocked
                + " acks=" + acks + " sent=" + sent);
            Require(Inbox(c) == 1024 && Held(c) == 64);
            Require(acks == acksAtSaturation);
            Require(Outbox(h, 1) == outboxBlocked && outboxBlocked > 0);
            // Local recovery: nothing the host still holds is needed to replay what is already
            // ours, and every frame of the saturated pipeline plays exactly once.
            int before = AkSoundEngine.calls;
            AkSoundEngine.positionResult = AKRESULT.AK_Success;
            Pumps(c, 200, now + 100f); now += 400f;
            Console.WriteLine("WIRE_STATE wire-recovered held=" + Held(c) + " inbox=" + Inbox(c)
                + " delta=" + (AkSoundEngine.calls - before) + " outbox=" + Outbox(h, 1)
                + " journal=" + (int)Member(Get(h, "authoredAudioJournal"), "Count"));
            Require(Held(c) == 0 && Inbox(c) == 0);
            Require(AkSoundEngine.calls - before == 64 + 1024);
            // Then the blocked window is admitted and the stream resumes, still exactly once.
            int beforeResume = AkSoundEngine.calls;
            for (int i = 0; i < 60; i++) { Pump(h, now + i); drain(); Pump(c, now + 100f + i); }
            Console.WriteLine("WIRE_STATE wire-resumed outbox=" + Outbox(h, 1) + " delta=" + (AkSoundEngine.calls - beforeResume)
                + " held=" + Held(c) + " inbox=" + Inbox(c)
                + " journal=" + (int)Member(Get(h, "authoredAudioJournal"), "Count"));
            Require(Outbox(h, 1) == 0);
            Require(AkSoundEngine.calls - beforeResume == (int)records);
            int settled = AkSoundEngine.calls;
            Pumps(c, 5, now + 80f);
            Require(AkSoundEngine.calls == settled);
        });
        // Pure in-memory probe of the hold scheduling itself: it drives the real
        // TryTakeAuthoredAudioPlayback through reflection over the real hold and order fields,
        // seeded with the exact starvation shape (first lease 63 frames + second lease 1 frame),
        // refilled to the 64-frame hold limit inside the existing 32-frame stream budget and
        // drained with the existing 8-frame hold budget per tick. It writes no file and makes no
        // Wwise call, so it measures the scheduling arithmetic alone: a continuously refilled
        // first lease may not starve the next lease forever.
        Test("probe-hold-scheduling-does-not-starve-the-next-lease", delegate {
            var c = Client();
            var hold = (Dictionary<ulong, List<byte[]>>)Get(c, "authoredAudioPlaybackHold");
            var order = (List<ulong>)Get(c, "authoredAudioPlaybackHoldOrder");
            hold.Clear(); order.Clear();
            var first = new List<byte[]>(); var second = new List<byte[]>();
            for (int i = 0; i < 63; i++) first.Add(HeldFrame(1, (ulong)(1000 + i)));
            second.Add(HeldFrame(2, 2000));
            hold.Add(1, first); hold.Add(2, second); order.Add(1); order.Add(2);
            Set(c, "authoredAudioPlaybackHeld", 64);
            int servedFirst = 0, servedSecond = 0, peakHeld = 64;
            for (int tick = 0; tick < 64; tick++)
            {
                // Refill inside the documented total bound: the second lease's frame still counts,
                // so the first lease is topped up to 63 while it is queued and the peak stays 64.
                while ((int)Get(c, "authoredAudioPlaybackHeld") < 64)
                {
                    first.Add(HeldFrame(1, (ulong)(3000 + tick * 8 + first.Count)));
                    Set(c, "authoredAudioPlaybackHeld", (int)Get(c, "authoredAudioPlaybackHeld") + 1);
                }
                int now = (int)Get(c, "authoredAudioPlaybackHeld");
                if (now > peakHeld) peakHeld = now;
                for (int i = 0; i < 8; i++)
                {
                    object[] args = new object[] { null };
                    if (!(bool)Invoke(c, "TryTakeAuthoredAudioPlayback", args)) break;
                    ulong lease = BitConverter.ToUInt64((byte[])args[0], 48);
                    if (lease == 1) servedFirst++; else if (lease == 2) servedSecond++;
                }
            }
            Console.WriteLine("PROBE_STATE servedFirst=" + servedFirst + " servedSecond=" + servedSecond
                + " held=" + Held(c) + " leases=" + HeldLeases(c) + " peakHeld=" + peakHeld
                + " wwiseCalls=" + AkSoundEngine.calls);
            Require(AkSoundEngine.calls == 0);
            Require(peakHeld <= 64);
            Require(servedFirst + servedSecond == 512);
            Require(servedSecond > 0);
        });
        // Real tick/inbox fairness: the stream phase keeps feeding the first lease (held, because
        // that lease is in the hold) and the hold phase keeps draining it, so it is never empty;
        // a second, healthy lease that is already held must still make bounded progress. The
        // same-lease FIFO order and the 64-frame hold bound stay asserted here.
        Test("playback-continuously-fed-lease-does-not-starve-other-leases", delegate {
            EtgMultiplayer.EtgMultiplayerPlugin h, c; var packet = PlaybackPacket(out h, out c);
            bool[] registration = { true }; bool[] placement = { true };
            // The first lease reaches the hold through a registration failure, the second one
            // through a placement failure, so neither of them has to keep failing afterwards.
            PoisonRegister(registration);
            AkSoundEngine.onPosition = delegate {
                float[] call = AkSoundEngine.positions[AkSoundEngine.positions.Count - 1];
                AkSoundEngine.positionResult = (placement[0] && call[0] == 5f) ? AKRESULT.AK_Fail : AKRESULT.AK_Success;
            };
            // Every PostEvent is captured with the emitter it was bound to, so the second lease's
            // progress is proven by a real post on its own emitter object, not by an attempt.
            var posts = new List<GameObject>();
            AkSoundEngine.during = delegate { posts.Add(AkSoundEngine.lastEmitter); };
            // The inbox admits strictly contiguous sequences, so the whole scenario shares one
            // counter: first lease 1, second lease 2, every later frame is a first-lease refill.
            ulong sequence = 1; float ax = 7f;
            Feed(c, Frame(packet, 1, 1, sequence, 4f)); sequence++;
            Pumps(c, 17, 1f);
            Require(Held(c) == 1 && HeldLeases(c) == 1 && AkSoundEngine.calls == 0);
            registration[0] = false;
            // The second lease is one failure away from the hold, and the first lease is refilled
            // in the same tick so that draining it can never empty it and never rotate it back.
            Set(c, "authoredAudioPlaybackRetrySequence", sequence);
            Set(c, "authoredAudioPlaybackRetryCount", 16);
            Feed(c, Frame(packet, 1, 2, sequence, 5f)); sequence++;
            for (int n = 0; n < 16; n++) { Feed(c, Frame(packet, 1, 1, sequence, ax)); sequence++; ax += 0.001f; }
            Pump(c, 5f);
            // The setup only pins the hold accounting and the untouched budgets: which lease the
            // hold phase served inside this very tick is exactly what this control measures.
            Require(Held(c) >= 9 && HeldLeases(c) >= 1 && AkSoundEngine.calls >= 1);
            placement[0] = false;
            // Fill the first lease up to the hold bound, then keep it topped up every tick: the
            // refill stays inside the untouched 32-frame stream budget and the 8-frame hold budget.
            for (int i = 0; i < 3; i++)
            {
                for (int n = 0; n < 32; n++) { Feed(c, Frame(packet, 1, 1, sequence, ax)); sequence++; ax += 0.001f; }
                Pump(c, 10f + i);
                // Bounded progress: one hold-phase tick is enough to serve the healthy second
                // lease, and it must be a real post on that lease's emitter, exactly once.
                if (i == 0) Require(SecondLeasePosts(posts) == 1);
            }
            for (int tick = 0; tick < 40; tick++)
            {
                for (int n = 0; n < 8; n++) { Feed(c, Frame(packet, 1, 1, sequence, ax)); sequence++; ax += 0.001f; }
                Pump(c, 20f + tick);
            }
            Console.WriteLine("FAIR_STATE calls=" + AkSoundEngine.calls + " held=" + Held(c)
                + " leases=" + HeldLeases(c) + " secondPosts=" + SecondLeasePosts(posts)
                + " inbox=" + Inbox(c));
            Require(AkSoundEngine.calls > 0);
            Require(Held(c) <= 64);
            // Exactly one successful post for the second lease, on its own emitter object: a
            // failed placement attempt is not evidence, and the frame is never replayed.
            Require(SecondLeasePosts(posts) == 1);
            // The second lease left the hold, which only a served frame does: a failed attempt
            // would have put it back. This is what separates bounded progress from a retry.
            Require(HeldLeases(c) == 1);
            // The first lease's own FIFO order is still intact: its placements never go backwards.
            float previous = 0f;
            foreach (float[] position in AkSoundEngine.positions)
            {
                if (position[0] < 6.5f) continue;
                Require(position[0] >= previous);
                previous = position[0];
            }
            AkSoundEngine.onPosition = null; AkSoundEngine.onRegister = null;
            AkSoundEngine.during = null;
            AkSoundEngine.positionResult = AKRESULT.AK_Success;
        });
    }
}
