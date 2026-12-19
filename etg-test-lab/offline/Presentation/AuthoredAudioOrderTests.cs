using System;
using UnityEngine;

public static partial class AudioCaptureTests
{
    private static void OrderPost(string name)
    {
        Post(name, new GameObject(), new tk2dSpriteAnimator(), 1);
    }

    private static void RequireOrder(Array records, ulong first, int count)
    {
        Require(records.Length == count);
        for (int i = 0; i < count; i++)
            Require((ulong)Value(records, i, "sequence") == first + (ulong)i);
    }

    private static void RunOrderCases()
    {
        for (int site = 1; site <= 4; site++)
        {
            int n = site;
            Test("order-hook-entry-before-nested-return-" + n, delegate {
                var p = New();
                object source = n < 3 ? (object)new tk2dSpriteAnimator()
                    : n == 3 ? (object)new AIActor() : new AudioAnimatorListener();
                AkSoundEngine.during = delegate { AkSoundEngine.during = null; OrderPost("nested"); };
                Play(source, n);
                Array records = Copy(p);
                RequireOrder(records, 1, 2);
                Require(ReferenceEquals(Value(records, 0, "source"), source));
                Require((string)Value(records, 1, "eventName") == "nested" && AkSoundEngine.calls == 2);
            });
        }
        Test("order-three-deep-entry-not-unwind", delegate {
            var p = New(); int depth = 0;
            AkSoundEngine.during = delegate {
                if (++depth < 3) OrderPost("event-" + depth);
            };
            OrderPost("event-0"); Array records = Copy(p);
            RequireOrder(records, 1, 3);
            for (int i = 0; i < 3; i++) Require((string)Value(records, i, "eventName") == "event-" + i);
            Require(AkSoundEngine.calls == 3);
        });
        foreach (int fill in new[] { 0, 254, 255, 256, 300 })
        {
            int count = fill;
            Test("order-ring-head-nested-insert-" + count, delegate {
                var p = New();
                for (int i = 0; i < count; i++) OrderPost("pre-" + i);
                AkSoundEngine.during = delegate { AkSoundEngine.during = null; OrderPost("inner"); };
                OrderPost("outer"); Array records = Copy(p);
                int kept = Math.Min(256, count + 2);
                RequireOrder(records, (ulong)(count + 3 - kept), kept);
                Require((string)Value(records, kept - 2, "eventName") == "outer");
                Require((string)Value(records, kept - 1, "eventName") == "inner");
                Require((long)Get(p, "authoredAudioReplaced") == count + 2 - kept);
            });
        }
        foreach (int nested in new[] { 255, 256, 300 })
        {
            int count = nested;
            Test("order-late-outer-keeps-newest-invocations-" + count, delegate {
                var p = New();
                AkSoundEngine.during = delegate {
                    AkSoundEngine.during = null;
                    for (int i = 0; i < count; i++) OrderPost("inner-" + i);
                };
                OrderPost("outer"); Array records = Copy(p);
                RequireOrder(records, (ulong)(count + 2 - 256), 256);
                Require((string)Value(records, 255, "eventName") == "inner-" + (count - 1));
                Require((string)Value(records, 0, "eventName") == (count == 255 ? "outer" : "inner-" + (count - 256)));
                Require((long)Get(p, "authoredAudioReplaced") == count + 1 - 256);
                Require((long)Get(p, "authoredAudioObserved") == count + 1 && AkSoundEngine.calls == count + 1);
            });
        }
        Test("order-copy-does-not-expose-unsettled-prefix", delegate {
            var p = New(); bool hidden = false;
            OrderPost("prior");
            AkSoundEngine.during = delegate {
                AkSoundEngine.during = null; OrderPost("inner");
                hidden = Copy(p).Length == 0 && Bound(p).Length == 0;
            };
            OrderPost("outer");
            Require(hidden); RequireOrder(Copy(p), 1, 3);
        });
        Test("order-native-exception-reserves-id-and-unblocks-copy", delegate {
            var p = New(); var error = new InvalidOperationException("order native failure");
            AkSoundEngine.during = delegate { throw error; };
            try { OrderPost("failed"); throw new Exception("missing native failure"); }
            catch (InvalidOperationException e) { Require(ReferenceEquals(e, error)); }
            AkSoundEngine.during = null; OrderPost("next");
            RequireOrder(Copy(p), 2, 1);
            Require((string)Value(Copy(p), 0, "eventName") == "next" && AkSoundEngine.calls == 2);
        });
        Test("order-inner-success-outer-throws-no-phantom", delegate {
            var p = New(); var error = new InvalidOperationException("outer failure");
            AkSoundEngine.during = delegate {
                AkSoundEngine.during = null; OrderPost("inner"); throw error;
            };
            try { OrderPost("outer"); throw new Exception("missing native failure"); }
            catch (InvalidOperationException e) { Require(ReferenceEquals(e, error)); }
            RequireOrder(Copy(p), 2, 1);
            OrderPost("next"); RequireOrder(Copy(p), 2, 2);
            Require((string)Value(Copy(p), 0, "eventName") == "inner");
        });
        Test("order-inner-throws-outer-catches-and-commits", delegate {
            var p = New(); var error = new InvalidOperationException("inner failure");
            AkSoundEngine.during = delegate {
                AkSoundEngine.during = delegate { throw error; };
                try { OrderPost("inner"); throw new Exception("missing native failure"); }
                catch (InvalidOperationException e) { Require(ReferenceEquals(e, error)); }
                AkSoundEngine.during = null;
            };
            OrderPost("outer"); OrderPost("next"); Array records = Copy(p);
            Require(records.Length == 2 && (ulong)Value(records, 0, "sequence") == 1
                && (ulong)Value(records, 1, "sequence") == 3);
            Require((string)Value(records, 0, "eventName") == "outer");
        });
        foreach (string change in new[] { "clear", "floor", "epoch", "wire" })
        {
            string fault = change;
            Test("order-nested-namespace-revokes-outer-" + fault, delegate {
                var p = New();
                AkSoundEngine.during = delegate {
                    AkSoundEngine.during = null;
                    if (fault == "clear") Invoke(p, "ClearAuthoredAudioCapture");
                    if (fault == "floor") Set(p, "hostFloorCounter", 3);
                    if (fault == "epoch") Set(p, "sessionEpoch", 8u);
                    if (fault == "wire") Set(p, "wireSessionId", Guid.NewGuid());
                    OrderPost("new");
                };
                OrderPost("old");
                RequireOrder(Copy(p), 2, 1);
                Require((string)Value(Copy(p), 0, "eventName") == "new" && (long)Get(p, "authoredAudioRefused") == 1);
            });
        }
        Test("order-last-sequence-belongs-to-outer-reservation", delegate {
            var p = New(); Set(p, "authoredAudioSequence", ulong.MaxValue - 1);
            AkSoundEngine.during = delegate { AkSoundEngine.during = null; OrderPost("inner"); };
            OrderPost("outer"); Array records = Copy(p);
            RequireOrder(records, ulong.MaxValue, 1);
            Require((string)Value(records, 0, "eventName") == "outer");
            Require(AkSoundEngine.calls == 2 && (long)Get(p, "authoredAudioRefused") == 1);
        });
        Test("order-bound-copy-matches-completed-invocations", delegate {
            var p = New(); var actor = new AIActor { audio = "outer" }; p.FixtureEnemy(17, actor, 2);
            AkSoundEngine.during = delegate {
                AkSoundEngine.during = null; actor.audio = "inner"; Play(actor, 3);
            };
            Play(actor, 3); Array records = Bound(p);
            RequireOrder(records, 1, 2);
            Require((string)Value(records, 0, "eventName") == "outer" && (string)Value(records, 1, "eventName") == "inner");
        });
        Test("order-offline-nesting-preserves-native-without-reservation", delegate {
            var p = New(); Set(p, "sessionStarted", false);
            AkSoundEngine.during = delegate { AkSoundEngine.during = null; OrderPost("inner"); };
            OrderPost("outer");
            Require(AkSoundEngine.calls == 2 && Copy(p).Length == 0 && (ulong)Get(p, "authoredAudioSequence") == 0);
        });
    }
}
