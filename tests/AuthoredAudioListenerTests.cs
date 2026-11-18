using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

// Native-service fixture: the product installs its actual transpiler on this body.
public class ActorAudioEvent
{
    public string eventTag = "tag", eventName = "listener_audio";
}
public class AudioAnimatorListener : UnityEngine.Component
{
    public AIActor aiActor;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public ActorAudioEvent[] animationAudioEvents = { new ActorAudioEvent() };
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Start()
    {
        spriteAnimator.AnimationEventTriggered += HandleAnimationEvent;
        if (spriteAnimator.CurrentClip != null)
            HandleAnimationEvent(spriteAnimator, spriteAnimator.CurrentClip, 0);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void HandleAnimationEvent(tk2dSpriteAnimator animator, tk2dSpriteAnimationClip clip, int frameNo)
    {
        tk2dSpriteAnimationFrame frame = clip.GetFrame(frameNo);
        for (int i = 0; i < animationAudioEvents.Length; i++)
            if (animationAudioEvents[i].eventTag == frame.eventInfo)
                AkSoundEngine.PostEvent(animationAudioEvents[i].eventName, gameObject);
    }
}
public static partial class AudioCaptureTests
{
    private static void StartListener(AudioAnimatorListener listener)
    {
        try { typeof(AudioAnimatorListener).GetMethod("Start", Private).Invoke(listener, null); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }
    private static AudioAnimatorListener OwnedListener(EtgMultiplayer.EtgMultiplayerPlugin p)
    {
        var listener = new AudioAnimatorListener { aiActor = new AIActor() };
        p.FixtureEnemy(17, listener.aiActor, 2);
        return listener;
    }
    private static void ListenerFault(string fault, EtgMultiplayer.EtgMultiplayerPlugin p, AudioAnimatorListener listener)
    {
        if (fault == "roster") p.FixtureRemoveEnemy(17);
        if (fault == "enable") EtgMultiplayer.EtgMultiplayerPlugin.EnemyEnableHook(listener.aiActor);
        if (fault == "owner") listener.aiActor = new AIActor();
        if (fault == "source") listener.destroyed = true;
        if (fault == "emitter") { listener.gameObject.FixtureEnable(false); listener.gameObject.FixtureEnable(true); }
    }
    private static void RunListenerCases()
    {
        Test("meduzi-intro-and-bank-admitted-on-site-four", delegate {
            var plugin = New(); var actor = new AIActor(); plugin.FixtureEnemy(17, actor, 2);
            Post("Play_UI_boss_intro_01", actor.gameObject, new GenericIntroDoer { aiActor = actor }, 4);
            Post("bank", actor.gameObject, new AIBulletBank { aiActor = actor }, 4);
            Require(Bound(plugin).Length == 2 && AkSoundEngine.calls == 2);
        });
        Test("spectre-explicit-copy-reparent", delegate {
            var plugin = New();
            var spectre = new AIActor { EnemyGuid = "spectre", healthHaver = new HealthHaver() };
            var other = new AIActor { EnemyGuid = "spectre", healthHaver = new HealthHaver() };
            spectre.gameObject.FixtureAttach(spectre); other.gameObject.FixtureAttach(other);
            plugin.FixtureEnemy(17, spectre, 2); plugin.FixtureEnemy(18, other, 2);
            var copy = new UnityEngine.GameObject("Spectre Copy");
            copy.transform.parent = spectre.transform;
            var animator = new tk2dSpriteAnimator { aiActor = spectre }; copy.FixtureAttach(animator);
            Play(animator, 1);
            Require(Bound(plugin).Length == 1);
            copy.transform.parent = null;
            Require(Bound(plugin).Length == 0);
            copy.transform.parent = other.transform;
            Play(animator, 2);
            Require(Bound(plugin).Length == 0);
            animator.aiActor = other;
            Play(animator, 2);
            Require(Bound(plugin).Length == 1 && (ulong)Value(Bound(plugin), 0, "sequence") == 3);
        });
        Test("explicit-boss-and-non-d2-attachments", delegate {
            foreach (bool boss in new[] { true, false }) {
                var plugin = New(); var actor = new AIActor { EnemyGuid = "dedicated", healthHaver = new HealthHaver { IsBoss = boss, HasHealthBar = boss } };
                plugin.FixtureEnemy(17, actor, 2); actor.gameObject.FixtureAttach(actor);
                var animator = new tk2dSpriteAnimator { aiActor = actor };
                animator.transform.parent = actor.transform;
                Play(animator, 1);
                Require(Bound(plugin).Length == 1);
            }
        });
        foreach (string scope in new[] { "d2", "unlisted", "gun", "boss", "unregistered", "reparent" })
        {
            string kind = scope;
            Test("child-frame-audio-" + kind, delegate {
                var plugin = New();
                var actor = new AIActor { EnemyGuid = "mech", healthHaver = new HealthHaver { IsBoss = kind == "boss", HasHealthBar = kind == "boss" } };
                actor.gameObject.FixtureAttach(actor);
                if (kind != "unregistered") plugin.FixtureEnemy(17, actor, 2);
                var child = new UnityEngine.GameObject(kind == "unlisted" ? "ad-hoc" : "vfx");
                child.transform.parent = actor.transform;
                if (kind == "gun") child.AddComponent<Gun>();
                var animator = new tk2dSpriteAnimator(); child.FixtureAttach(animator);
                Play(animator, 1); Play(animator, 2);
                if (kind == "reparent") child.transform.parent = null;
                Require(Bound(plugin).Length == (kind == "d2" ? 2 : 0) && AkSoundEngine.calls == 2);
            });
        }
        Test("Fusebomb SubbossBar D2 intro_flame frame 8", delegate {
            var plugin = New(); var actor = new AIActor { EnemyGuid = "Fusebomb", healthHaver = new HealthHaver { IsBoss = true } };
            actor.gameObject.FixtureAttach(actor); plugin.FixtureEnemy(17, actor, 2);
            var flame = new UnityEngine.GameObject("flame vfx"); flame.transform.parent = actor.transform;
            var animator = new tk2dSpriteAnimator(); flame.FixtureAttach(animator);
            Post("Play_BOSS_FuseBomb_Intro_01", flame, animator, 1);
            Require(Bound(plugin).Length == 1);
        });
        Test("Meduzi intro BF root events", delegate {
            var plugin = New(); var actor = new AIActor(); plugin.FixtureEnemy(17, actor, 2);
            var animator = new tk2dSpriteAnimator { aiActor = actor }; actor.gameObject.FixtureAttach(animator);
            string[] events = { "Play_VO_gorgun_laugh_02", "Play_ENM_gorgun_dive_02", "Play_ENM_gorgun_breech_02" };
            foreach (string name in events) Post(name, actor.gameObject, animator, 1);
            var observations = Bound(plugin);
            Require(observations.Length == 3 && AkSoundEngine.calls == 3);
            for (int index = 0; index < events.Length; index++) Require((string)Value(observations, index, "eventName") == events[index]);
        });
        Test("listener-installed-fourth-site", delegate {
            var p = New(); var listener = new AudioAnimatorListener();
            Play(listener, 4); Array a = Copy(p);
            Require(AkSoundEngine.calls == 1 && a.Length == 1 && (byte)Value(a, 0, "site") == 4);
            Require(ReferenceEquals(Value(a, 0, "source"), listener));
            Require(ReferenceEquals(Value(a, 0, "emitter"), listener.gameObject));
            Require((string)Value(a, 0, "eventName") == "listener_audio" && (uint)Value(a, 0, "playingId") == 42);
        });
        Test("listener-start-frame-zero-and-subscribed-event", delegate {
            var p = New(); var listener = new AudioAnimatorListener();
            listener.spriteAnimator.CurrentClip = new tk2dSpriteAnimationClip();
            StartListener(listener);
            listener.spriteAnimator.AnimationEventTriggered(listener.spriteAnimator, listener.spriteAnimator.CurrentClip, 0);
            Array a = Copy(p);
            Require(AkSoundEngine.calls == 2 && a.Length == 2 && (ulong)Value(a, 1, "sequence") == 2);
        });
        Test("listener-start-without-clip-still-subscribes", delegate {
            var p = New(); var listener = new AudioAnimatorListener(); StartListener(listener);
            Require(AkSoundEngine.calls == 0 && Copy(p).Length == 0);
            listener.spriteAnimator.AnimationEventTriggered(listener.spriteAnimator, new tk2dSpriteAnimationClip(), 0);
            Require(AkSoundEngine.calls == 1 && Copy(p).Length == 1);
        });
        Test("listener-unmatched-tag-preserves-other-subscribers", delegate {
            var p = New(); var listener = new AudioAnimatorListener();
            listener.animationAudioEvents[0].eventTag = "other"; int callbacks = 0;
            listener.spriteAnimator.AnimationEventTriggered += delegate { callbacks++; };
            StartListener(listener);
            listener.spriteAnimator.AnimationEventTriggered(listener.spriteAnimator, new tk2dSpriteAnimationClip(), 0);
            Require(AkSoundEngine.calls == 0 && Copy(p).Length == 0 && callbacks == 1);
        });
        Test("listener-duplicate-tag-posts-each-native-row", delegate {
            var p = New(); var listener = new AudioAnimatorListener();
            listener.animationAudioEvents = new[] { new ActorAudioEvent(), new ActorAudioEvent { eventName = "second" } };
            Play(listener, 4); Array a = Copy(p);
            Require(AkSoundEngine.calls == 2 && a.Length == 2);
            Require((string)Value(a, 0, "eventName") == "listener_audio" && (string)Value(a, 1, "eventName") == "second");
        });
        Test("listener-identical-native-posts-not-deduplicated-by-playing-id", delegate {
            var p = New(); var listener = new AudioAnimatorListener();
            listener.animationAudioEvents = new[] { new ActorAudioEvent(), new ActorAudioEvent() };
            Play(listener, 4); Array a = Copy(p);
            Require(AkSoundEngine.calls == 2 && a.Length == 2 && (ulong)Value(a, 1, "sequence") == 2);
        });
        foreach (bool child in new[] { false, true })
        {
            bool nested = child;
            Test("listener-quarantine-" + (nested ? "child" : "root"), delegate {
                var p = New(); Set(p, "IsClient", true); var listener = new AudioAnimatorListener();
                var marked = nested ? new UnityEngine.GameObject() : listener.gameObject;
                marked.AddComponent<EtgMultiplayer.NativeEnemyQuarantine>();
                if (nested) listener.transform.parent = marked.transform;
                int callbacks = 0; StartListener(listener);
                listener.spriteAnimator.AnimationEventTriggered += delegate { callbacks++; };
                listener.spriteAnimator.AnimationEventTriggered(listener.spriteAnimator, new tk2dSpriteAnimationClip(), 0);
                Require(AkSoundEngine.calls == 0 && Copy(p).Length == 0 && callbacks == 1);
            });
        }
        Test("listener-quarantine-before-session-with-disabled-marker", delegate {
            var p = New(); Set(p, "IsClient", true); Set(p, "sessionStarted", false);
            var listener = new AudioAnimatorListener();
            listener.gameObject.AddComponent<EtgMultiplayer.NativeEnemyQuarantine>().enabled = false;
            Play(listener, 4); Require(AkSoundEngine.calls == 0);
        });
        Test("listener-quarantine-authority-is-not-callback-animator", delegate {
            var p = New(); Set(p, "IsClient", true); var listener = new AudioAnimatorListener();
            listener.spriteAnimator.gameObject.AddComponent<EtgMultiplayer.NativeEnemyQuarantine>();
            StartListener(listener);
            listener.spriteAnimator.AnimationEventTriggered(listener.spriteAnimator, new tk2dSpriteAnimationClip(), 0);
            Require(AkSoundEngine.calls == 1 && Copy(p).Length == 0);
        });
        foreach (string role in new[] { "host", "offline", "no-plugin" })
        {
            string mode = role;
            Test("listener-native-exception-" + mode, delegate {
                var p = New(); var listener = new AudioAnimatorListener();
                listener.gameObject.AddComponent<EtgMultiplayer.NativeEnemyQuarantine>();
                if (mode == "offline") Set(p, "sessionStarted", false);
                if (mode == "no-plugin") EtgMultiplayer.EtgMultiplayerPlugin.Instance = null;
                Play(listener, 4); Require(AkSoundEngine.calls == 1);
                Require(Copy(p).Length == (mode == "host" ? 1 : 0));
            });
        }
        Test("listener-native-failure-retains-exact-exception", delegate {
            var p = New(); var listener = OwnedListener(p); var error = new Exception("listener native failure");
            AkSoundEngine.during = delegate { throw error; };
            try { Play(listener, 4); throw new Exception("missing native exception"); }
            catch (Exception e) { Require(ReferenceEquals(e, error)); }
            Require(AkSoundEngine.calls == 1 && Copy(p).Length == 0 && Bound(p).Length == 0);
        });
        Test("listener-owner-bound-to-listener-not-callback-animator", delegate {
            var p = New(); var listener = OwnedListener(p);
            listener.spriteAnimator.aiActor = new AIActor(); p.FixtureEnemy(18, listener.spriteAnimator.aiActor, 2);
            StartListener(listener);
            listener.spriteAnimator.AnimationEventTriggered(listener.spriteAnimator, new tk2dSpriteAnimationClip(), 0);
            Array a = Bound(p); Require(a.Length == 1);
            object owner = Value(a, 0, "owner");
            Require((int)owner.GetType().GetField("id").GetValue(owner) == 17);
            Require(ReferenceEquals(Value(a, 0, "source"), listener));
        });
        foreach (string fault in new[] { "roster", "enable", "owner", "source", "emitter" })
        {
            string change = fault;
            Test("listener-reentrant-revocation-" + change, delegate {
                var p = New(); var listener = OwnedListener(p);
                AkSoundEngine.during = delegate { ListenerFault(change, p, listener); };
                Play(listener, 4);
                Require(AkSoundEngine.calls == 1 && Copy(p).Length == 0 && (long)Get(p, "authoredAudioRefused") == 1);
            });
            Test("listener-retained-revocation-" + change, delegate {
                var p = New(); var listener = OwnedListener(p); Play(listener, 4);
                Require(Bound(p).Length == 1);
                ListenerFault(change, p, listener);
                Require(Bound(p).Length == 0 && Copy(p).Length == 1);
            });
        }
        foreach (string kind in new[] { "unregistered", "companion", "no-actor", "wrong-floor", "ambiguous" })
        {
            string mode = kind;
            Test("listener-unmapped-still-observed-" + mode, delegate {
                var p = New(); var listener = OwnedListener(p);
                if (mode == "unregistered") p.FixtureRemoveEnemy(17);
                if (mode == "companion") listener.aiActor.CompanionOwner = new object();
                if (mode == "no-actor") listener.aiActor = null;
                if (mode == "wrong-floor") p.FixtureEnemy(17, listener.aiActor, 3);
                if (mode == "ambiguous") p.FixtureEnemy(18, listener.aiActor, 2);
                Play(listener, 4);
                Require(AkSoundEngine.calls == 1 && Copy(p).Length == 1 && Bound(p).Length == 0);
            });
        }
        Test("listener-reenable-keeps-only-new-roster-lease", delegate {
            var p = New(); var listener = OwnedListener(p); Play(listener, 4);
            EtgMultiplayer.EtgMultiplayerPlugin.EnemyEnableHook(listener.aiActor); Play(listener, 4);
            Array a = Bound(p);
            Require(a.Length == 1 && (ulong)Value(a, 0, "sequence") == 2 && Copy(p).Length == 2);
        });
        Test("listener-capacity-and-clear-do-not-republish-history", delegate {
            var p = New(); var listener = OwnedListener(p);
            for (int i = 0; i < 300; i++) Play(listener, 4);
            Require(Copy(p).Length == 256 && Bound(p).Length == 256 && (long)Get(p, "authoredAudioReplaced") == 44);
            Invoke(p, "ClearAuthoredAudioCapture"); Play(listener, 4);
            Require(Bound(p).Length == 1 && (ulong)Value(Bound(p), 0, "sequence") == 301);
        });
        Test("listener-source-type-gate-retained", delegate {
            var p = New();
            Post("wrong-actor", new UnityEngine.GameObject(), new AIActor(), 4);
            Post("wrong-listener", new UnityEngine.GameObject(), new AudioAnimatorListener(), 3);
            Post("unknown-site", new UnityEngine.GameObject(), new AudioAnimatorListener(), 5);
            Require(AkSoundEngine.calls == 3 && Copy(p).Length == 0 && (long)Get(p, "authoredAudioRefused") == 3);
        });
        Test("listener-transpiler-strict-call-count", delegate {
            Reject(delegate { Transform(new List<CodeInstruction>(), Site(4)); });
            Reject(delegate { Transform(new List<CodeInstruction> { NativeCall(), NativeCall() }, Site(4)); });
        });
        Test("listener-transpiler-exact-source-and-site", delegate {
            var changed = Transform(new List<CodeInstruction> { NativeCall() }, Site(4));
            Require(changed.Count == 3 && changed[0].opcode == OpCodes.Ldarg_0 && (int)changed[1].operand == 4);
            Require(Equals(changed[2].operand, Plugin.GetMethod("PostAuthoredAudio")));
        });
    }
}
