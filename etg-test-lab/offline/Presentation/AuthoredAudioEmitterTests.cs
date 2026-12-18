using System;
using UnityEngine;

public static partial class AudioCaptureTests
{
    private static Array Bound(object p) { return (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations"); }

    private static void ChangeEmitter(GameObject emitter, string fault)
    {
        if (fault == "cycle") { emitter.FixtureEnable(false); emitter.FixtureEnable(true); }
        if (fault == "disable") emitter.FixtureEnable(false);
        if (fault == "component-disable") emitter.FixtureDisableComponents();
        if (fault == "destroy-component") emitter.FixtureDestroyComponents();
        if (fault == "reparent") emitter.FixtureSignal("OnTransformParentChanged");
    }

    private static void RunEmitterCases()
    {
        foreach (string phase in new[] { "during", "retained" })
            foreach (string fault in new[] { "cycle", "disable", "component-disable", "destroy-component", "reparent" })
            {
                string when = phase, change = fault;
                Test("emitter-" + when + "-" + change, delegate {
                    var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
                    if (when == "during") AkSoundEngine.during = delegate { ChangeEmitter(actor.emitter, change); };
                    Play(actor, 3);
                    if (when == "retained") ChangeEmitter(actor.emitter, change);
                    Require(AkSoundEngine.calls == 1 && Bound(p).Length == 0);
                    Require(Copy(p).Length == (when == "during" ? 0 : 1));
                });
            }
        Test("emitter-new-lease-same-object-same-playing-id", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            Play(actor, 3); ChangeEmitter(actor.emitter, "cycle"); Play(actor, 3);
            Array kept = Bound(p);
            Require(kept.Length == 1 && (ulong)Value(kept, 0, "sequence") == 2);
            Require((uint)Value(kept, 0, "playingId") == 42 && Copy(p).Length == 2);
        });
        Test("emitter-replacement-component-cannot-revive-history", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            Play(actor, 3); actor.emitter.FixtureDestroyComponents(); Play(actor, 3);
            Require(Bound(p).Length == 1 && (ulong)Value(Bound(p), 0, "sequence") == 2);
            Require(actor.emitter.FixtureComponentCount == 1);
        });
        Test("emitter-disabled-component-cannot-capture-new-post", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            Play(actor, 3); actor.emitter.FixtureDisableComponents(); Play(actor, 3);
            Require(AkSoundEngine.calls == 2 && Copy(p).Length == 2 && Bound(p).Length == 0);
        });
        foreach (string state in new[] { "inactive", "attachment-failure" })
        {
            string invalid = state;
            Test("emitter-unavailable-" + invalid, delegate {
                var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
                actor.emitter.active = invalid != "inactive";
                actor.emitter.failAttachment = invalid == "attachment-failure";
                Require(Post("native", actor.emitter, actor, 3) == 42);
                Require(AkSoundEngine.calls == 1 && Copy(p).Length == 1 && Bound(p).Length == 0);
            });
        }
        Test("emitter-not-inferred-after-native-activation", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            actor.emitter.active = false;
            AkSoundEngine.during = delegate { actor.emitter.FixtureEnable(true); };
            Play(actor, 3);
            Require(Copy(p).Length == 1 && Bound(p).Length == 0);
        });
        Test("emitter-native-failure-remains-original", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            var error = new InvalidOperationException("original post");
            actor.emitter.failAttachment = true; AkSoundEngine.during = delegate { throw error; };
            try { Play(actor, 3); throw new Exception("missing exception"); }
            catch (InvalidOperationException e) { Require(ReferenceEquals(e, error)); }
            Require(AkSoundEngine.calls == 1 && Copy(p).Length == 0);
        });
        Test("emitter-lifecycle-does-not-revoke-other-emitter", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            var first = new GameObject(); var second = new GameObject();
            Post("same_event", first, actor, 3); Post("same_event", second, actor, 3);
            ChangeEmitter(first, "cycle"); Array kept = Bound(p);
            Require(kept.Length == 1 && ReferenceEquals(Value(kept, 0, "emitter"), second));
        });
        Test("emitter-shared-by-two-owners-revokes-both", delegate {
            var p = New(); var first = new AIActor(); var second = new AIActor();
            p.FixtureEnemy(17, first, 2); p.FixtureEnemy(18, second, 2);
            var emitter = new GameObject();
            Post("a", emitter, first, 3); Post("b", emitter, second, 3);
            Require(Bound(p).Length == 2); ChangeEmitter(emitter, "cycle");
            Require(Bound(p).Length == 0 && emitter.FixtureComponentCount == 1);
        });
        Test("emitter-saturation-does-not-revive-lease", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            for (int i = 0; i < 300; i++) Play(actor, 3);
            ChangeEmitter(actor.emitter, "cycle"); Play(actor, 3);
            Require(Bound(p).Length == 1 && (ulong)Value(Bound(p), 0, "sequence") == 301);
            Require(Copy(p).Length == 256 && actor.emitter.FixtureComponentCount == 1);
        });
        foreach (string role in new[] { "client", "unregistered", "stopped" })
        {
            string mode = role;
            Test("emitter-no-instrumentation-" + mode, delegate {
                var p = New(); var actor = new AIActor();
                if (mode != "unregistered") p.FixtureEnemy(17, actor, 2);
                if (mode == "client") Set(p, "IsClient", true);
                if (mode == "stopped") Set(p, "sessionStarted", false);
                Play(actor, 3);
                Require(AkSoundEngine.calls == 1 && actor.emitter.FixtureComponentCount == 0);
            });
        }
        Test("emitter-clear-does-not-rotate-unrelated-native-lifetime", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            Play(actor, 3); Invoke(p, "ClearAuthoredAudioCapture"); Play(actor, 3);
            Require(Bound(p).Length == 1 && actor.emitter.FixtureComponentCount == 1);
        });
    }
}
