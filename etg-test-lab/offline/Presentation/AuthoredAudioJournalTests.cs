using System;
using System.Reflection;

public static partial class AudioCaptureTests
{
    private static object Journal(object plugin) { return Get(plugin, "authoredAudioJournal"); }
    private static object JournalCall(object journal, string name, params object[] arguments)
    {
        MethodInfo method = journal.GetType().GetMethod(name);
        if (method == null) throw new MissingMethodException(name);
        return method.Invoke(journal, arguments);
    }
    private static T JournalProperty<T>(object journal, string name)
    {
        PropertyInfo property = journal.GetType().GetProperty(name);
        if (property == null) throw new MissingMemberException(name);
        return (T)property.GetValue(journal, null);
    }
    private static object JournalHead(object journal, ulong expected)
    {
        object[] arguments = { 0UL, null };
        Require((bool)JournalCall(journal, "TryPeek", arguments));
        Require((ulong)arguments[0] == expected);
        return arguments[1];
    }
    private static bool JournalEmpty(object journal)
    {
        return !(bool)JournalCall(journal, "TryPeek", new object[] { 0UL, null });
    }
    private static void JournalAck(object journal, ulong sequence)
    {
        Require((bool)JournalCall(journal, "Acknowledge", sequence));
    }
    private static AIActor JournalActor(EtgMultiplayer.EtgMultiplayerPlugin plugin)
    {
        var actor = new AIActor();
        plugin.FixtureEnemy(17, actor, 2);
        return actor;
    }
    private static string JournalName(object record)
    {
        return (string)record.GetType().GetField("eventName").GetValue(record);
    }
    private static void RunJournalCases()
    {
        foreach (int size in new[] { 1, 256, 257, 600, 1024 })
        {
            int count = size;
            Test("journal-native-records-survive-ring-overwrite-" + count, delegate {
                var p = New(); var actor = JournalActor(p);
                for (int i = 0; i < count; i++) { actor.audio = "event-" + i; Play(actor, 3); }
                if (Field("authoredAudioJournal") == null)
                {
                    Array history = Bound(p);
                    Require(history.Length == count);
                    for (int i = 0; i < count; i++)
                        Require((string)Value(history, i, "eventName") == "event-" + i);
                    return;
                }
                object journal = Journal(p);
                Require(JournalProperty<int>(journal, "Count") == count);
                for (int i = 0; i < count; i++)
                {
                    Require(JournalName(JournalHead(journal, (ulong)i + 1)) == "event-" + i);
                    JournalAck(journal, (ulong)i + 1);
                }
                Require(JournalEmpty(journal) && JournalProperty<int>(journal, "Count") == 0);
                Require(!JournalProperty<bool>(journal, "NeedsBaseline"));
                Require(Copy(p).Length == Math.Min(256, count) && AkSoundEngine.calls == count);
            });
        }
        Test("journal-overflow-retains-prefix-and-latches-exact-gap", delegate {
            var p = New(); var actor = JournalActor(p);
            for (int i = 0; i < 1026; i++) Play(actor, 3);
            object journal = Journal(p);
            Require(JournalProperty<int>(journal, "Count") == 1024);
            Require(JournalProperty<bool>(journal, "NeedsBaseline"));
            Require(JournalProperty<ulong>(journal, "FirstMissingSequence") == 1025);
            Require(JournalProperty<long>(journal, "CapacityRefusals") == 2);
            for (ulong i = 1; i <= 1024; i++) { JournalHead(journal, i); JournalAck(journal, i); }
            Require(JournalEmpty(journal) && JournalProperty<bool>(journal, "NeedsBaseline"));
            Play(actor, 3); JournalHead(journal, 1027);
            Require(JournalProperty<ulong>(journal, "FirstMissingSequence") == 1025 && AkSoundEngine.calls == 1027);
        });
        foreach (int nested in new[] { 1, 256, 600 })
        {
            int count = nested;
            Test("journal-reserve-before-native-preserves-nested-prefix-" + count, delegate {
                var p = New(); var actor = JournalActor(p); actor.audio = "outer";
                bool blocked = false;
                AkSoundEngine.during = delegate {
                    AkSoundEngine.during = null;
                    for (int i = 0; i < count; i++) { actor.audio = "inner-" + i; Play(actor, 3); }
                    blocked = JournalEmpty(Journal(p));
                };
                Play(actor, 3); object journal = Journal(p);
                Require(blocked && JournalName(JournalHead(journal, 1)) == "outer");
                JournalAck(journal, 1);
                for (int i = 0; i < count; i++)
                {
                    Require(JournalName(JournalHead(journal, (ulong)i + 2)) == "inner-" + i);
                    JournalAck(journal, (ulong)i + 2);
                }
                Require(JournalEmpty(journal));
            });
        }
        Test("journal-capacity-reserved-for-outer-not-return-order", delegate {
            var p = New(); var actor = JournalActor(p);
            for (int i = 0; i < 1023; i++) Play(actor, 3);
            actor.audio = "outer";
            AkSoundEngine.during = delegate {
                AkSoundEngine.during = null; actor.audio = "inner"; Play(actor, 3);
            };
            Play(actor, 3); object journal = Journal(p);
            for (ulong i = 1; i <= 1023; i++) JournalAck(journal, i);
            Require(JournalName(JournalHead(journal, 1024)) == "outer");
            Require(JournalProperty<ulong>(journal, "FirstMissingSequence") == 1025);
        });
        Test("journal-native-exception-cancels-reservation-not-inner", delegate {
            var p = New(); var actor = JournalActor(p);
            var error = new InvalidOperationException("journal native failure");
            AkSoundEngine.during = delegate {
                AkSoundEngine.during = null; actor.audio = "inner"; Play(actor, 3); throw error;
            };
            try { Play(actor, 3); throw new Exception("missing native failure"); }
            catch (InvalidOperationException caught) { Require(ReferenceEquals(caught, error)); }
            object journal = Journal(p);
            Require(JournalProperty<int>(journal, "Count") == 1);
            Require(JournalName(JournalHead(journal, 2)) == "inner");
            Require(!JournalProperty<bool>(journal, "NeedsBaseline"));
        });
        Test("journal-native-zero-playing-id-is-retained-control-event", delegate {
            var p = New(); var actor = JournalActor(p); AkSoundEngine.result = 0; Play(actor, 3);
            object record = JournalHead(Journal(p), 1);
            Require((uint)record.GetType().GetField("playingId").GetValue(record) == 0);
        });
        foreach (string mode in new[] { "unbound", "companion", "offline", "client", "emitter", "late-owner" })
        {
            string fault = mode;
            Test("journal-explicit-nonadmission-" + fault, delegate {
                var p = New(); var actor = new AIActor();
                if (fault != "unbound" && fault != "late-owner") p.FixtureEnemy(17, actor, 2);
                if (fault == "companion") actor.CompanionOwner = new object();
                if (fault == "offline") Set(p, "sessionStarted", false);
                if (fault == "client") Set(p, "IsClient", true);
                if (fault == "emitter") actor.emitter.failAttachment = true;
                int nativeCount = -1;
                AkSoundEngine.during = delegate {
                    nativeCount = JournalProperty<int>(Journal(p), "Count");
                    if (fault == "late-owner") p.FixtureEnemy(17, actor, 2);
                };
                Play(actor, 3);
                Require(nativeCount == 0);
                Require(JournalEmpty(Journal(p)) && JournalProperty<int>(Journal(p), "Count") == 0);
                Require(AkSoundEngine.calls == 1);
            });
        }
        foreach (string mode in new[] { "owner-gone", "owner-renewed", "emitter-renewed", "invalid-name" })
        {
            string fault = mode;
            Test("journal-invalid-completion-cancels-reserved-head-" + fault, delegate {
                var p = New(); var actor = JournalActor(p);
                if (fault == "invalid-name") actor.audio = new string('a', 257);
                AkSoundEngine.during = delegate {
                    if (fault == "owner-gone") p.FixtureRemoveEnemy(17);
                    if (fault == "owner-renewed") Invoke(p, "RenewAuthoredAudioEnemyLease", actor);
                    if (fault == "emitter-renewed") actor.emitter.FixtureSignal("OnTransformParentChanged");
                };
                Play(actor, 3);
                Require(JournalEmpty(Journal(p)) && JournalProperty<int>(Journal(p), "Count") == 0);
            });
        }
        foreach (string mode in new[] { "clear", "floor", "epoch", "wire" })
        {
            string fault = mode;
            Test("journal-namespace-renewal-fences-inflight-completion-" + fault, delegate {
                var p = New(); var actor = JournalActor(p);
                Play(actor, 3); object old = Journal(p);
                AkSoundEngine.during = delegate {
                    AkSoundEngine.during = null;
                    if (fault == "clear") Invoke(p, "ClearAuthoredAudioCapture");
                    if (fault == "floor") { Set(p, "hostFloorCounter", 3); p.FixtureEnemy(17, actor, 3); }
                    if (fault == "epoch") Set(p, "sessionEpoch", 8u);
                    if (fault == "wire") Set(p, "wireSessionId", Guid.NewGuid());
                    actor.audio = "new-scope"; Play(actor, 3);
                };
                Play(actor, 3);
                Require(!ReferenceEquals(old, Journal(p)));
                Require(JournalEmpty(old) && JournalProperty<int>(old, "Count") == 0);
                Require(JournalName(JournalHead(Journal(p), 3)) == "new-scope");
            });
        }
        Test("journal-ack-cannot-skip-head-or-rewrite-committed-record", delegate {
            var p = New(); var actor = JournalActor(p); Play(actor, 3); Play(actor, 3);
            object journal = Journal(p), original = JournalHead(journal, 1);
            Require(!(bool)JournalCall(journal, "Acknowledge", 2UL));
            Require(!(bool)JournalCall(journal, "Reserve", 1UL));
            Require(!(bool)JournalCall(journal, "Complete", 1UL, original));
            Require(!(bool)JournalCall(journal, "Cancel", 1UL));
            Require(JournalProperty<int>(journal, "Count") == 2);
            JournalAck(journal, 1);
            Require(!(bool)JournalCall(journal, "Acknowledge", 1UL));
            JournalHead(journal, 2);
        });
        Test("journal-reserved-head-cannot-be-acknowledged", delegate {
            var p = New(); var actor = JournalActor(p); bool refused = false;
            AkSoundEngine.during = delegate {
                refused = !(bool)JournalCall(Journal(p), "Acknowledge", 1UL)
                    && JournalProperty<int>(Journal(p), "Count") == 1;
            };
            Play(actor, 3); Require(refused); JournalHead(Journal(p), 1);
        });
        Test("journal-sequence-exhaustion-does-not-wrap-or-hide-gap", delegate {
            var p = New(); var actor = JournalActor(p);
            Set(p, "authoredAudioSequence", ulong.MaxValue - 1);
            Play(actor, 3); Play(actor, 3);
            object journal = Journal(p); JournalHead(journal, ulong.MaxValue);
            Require(JournalProperty<bool>(journal, "NeedsBaseline"));
            Require(JournalProperty<bool>(journal, "SequenceExhausted"));
            Require(JournalProperty<int>(journal, "Count") == 1 && AkSoundEngine.calls == 2);
        });
    }
}
