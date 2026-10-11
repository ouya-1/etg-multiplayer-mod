using System;
using UnityEngine;

namespace EtgMultiplayer
{
    // Only the marker's presence is needed here; native renderer/obstacle work is not simulated.
    public sealed class NativeEnemyQuarantine : MonoBehaviour { }
}

public static partial class AudioCaptureTests
{
    private static Component QuarantinedSource(int site, bool child)
    {
        Component source = site == 3 ? (Component)new AIActor() : new tk2dSpriteAnimator();
        GameObject root = child ? new GameObject() : source.gameObject;
        if (child) source.transform.parent = root.transform;
        root.AddComponent<EtgMultiplayer.NativeEnemyQuarantine>();
        return source;
    }

    private static void RunQuarantineAudioCases()
    {
        for (int site = 1; site <= 3; site++)
            foreach (bool child in new[] { false, true })
            {
                int n = site; bool nested = child;
                Test("quarantine-installed-site-" + n + (nested ? "-child" : "-root"), delegate {
                    var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false);
                    Component source = QuarantinedSource(n, nested);
                    Play(source, n);
                    Require(AkSoundEngine.calls == 0 && Copy(p).Length == 0);
                    Require((int)source.GetType().GetField("callbacks").GetValue(source) == 1);
                });
            }
        Test("quarantine-invalid-playing-id-without-native", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false);
            Component source = QuarantinedSource(3, false);
            AkSoundEngine.during = delegate { throw new Exception("must not enter Wwise"); };
            Require(Post("global_audio", new GameObject(), source, 3) == 0 && AkSoundEngine.calls == 0);
        });
        Test("quarantine-disabled-marker-still-owns-suppression", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false);
            Component source = QuarantinedSource(1, false);
            source.gameObject.FixtureDisableComponents();
            Play(source, 1); Require(AkSoundEngine.calls == 0);
        });
        Test("quarantine-before-session-start", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false); Set(p, "sessionStarted", false);
            Play(QuarantinedSource(1, false), 1); Require(AkSoundEngine.calls == 0);
        });
        Test("quarantine-role-change-not-cached", delegate {
            var p = New(); Component source = QuarantinedSource(1, false);
            Set(p, "IsClient", true); Set(p, "hosting", false);
            Play(source, 1); Require(AkSoundEngine.calls == 0);
            Set(p, "IsClient", false);
            Play(source, 1); Require(AkSoundEngine.calls == 1);
        });
        Test("quarantine-reparent-not-cached", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false);
            Component source = QuarantinedSource(1, true);
            Play(source, 1); Require(AkSoundEngine.calls == 0);
            Transform root = source.transform.parent; source.transform.parent = null;
            Play(source, 1); Require(AkSoundEngine.calls == 1);
            source.transform.parent = root;
            Play(source, 1); Require(AkSoundEngine.calls == 1);
        });
        Test("quarantine-destroyed-marker-does-not-stick", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false);
            Component source = QuarantinedSource(1, false);
            Play(source, 1); Require(AkSoundEngine.calls == 0);
            source.gameObject.FixtureDestroyComponents();
            Play(source, 1); Require(AkSoundEngine.calls == 1);
        });
        Test("quarantine-deep-ancestor", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false);
            Component source = QuarantinedSource(1, true);
            var middle = new GameObject(); middle.transform.parent = source.transform.parent;
            source.transform.parent = middle.transform;
            Play(source, 1); Require(AkSoundEngine.calls == 0);
        });
        foreach (string role in new[] { "host", "offline", "no-plugin" })
        {
            string mode = role;
            Test("quarantine-exception-" + mode, delegate {
                var p = New(); Component source = QuarantinedSource(3, false);
                if (mode == "offline") { Set(p, "hosting", false); Set(p, "sessionStarted", false); }
                if (mode == "no-plugin") EtgMultiplayer.EtgMultiplayerPlugin.Instance = null;
                Require(Post("native", new GameObject(), source, 3) == 42 && AkSoundEngine.calls == 1);
            });
        }
        Test("quarantine-source-not-emitter-authority", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false);
            var emitter = new GameObject(); emitter.AddComponent<EtgMultiplayer.NativeEnemyQuarantine>();
            Require(Post("local_player", emitter, new tk2dSpriteAnimator(), 1) == 42 && AkSoundEngine.calls == 1);
        });
        Test("quarantine-unmarked-companion-unchanged", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false);
            var actor = new AIActor { CompanionOwner = new object() };
            Play(actor, 3); Require(AkSoundEngine.calls == 1 && actor.callbacks == 1);
        });
        Test("quarantine-unmarked-enemy-unchanged", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false);
            var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            Play(actor, 3); Require(AkSoundEngine.calls == 1 && actor.callbacks == 1);
        });
        Test("quarantine-null-source-native-exception-unchanged", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "hosting", false);
            var error = new InvalidOperationException("original native");
            AkSoundEngine.during = delegate { throw error; };
            try { Post("native", new GameObject(), null, 1); throw new Exception("missing failure"); }
            catch (InvalidOperationException e) { Require(ReferenceEquals(e, error)); }
            Require(AkSoundEngine.calls == 1);
        });
    }
}
