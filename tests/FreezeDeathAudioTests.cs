#if AUTHORED_AUDIO_FREEZE_DEATH
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

public sealed class FreezeDeathClosure
{
    public AIActor actor;
    public GameActorFreezeEffect effect;

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal void Invoke(UnityEngine.Vector2 direction)
    {
        if (!actor.IsFrozen) return;
        effect.DestroyCrystals();
        AkSoundEngine.PostEvent("Play_OBJ_crystal_shatter_01",
            GameManager.Instance.PrimaryPlayer.gameObject);
        actor.FreezeAmount = 0f;
        if (effect.ShouldVanishOnDeath(actor))
        {
            actor.ForceDeath(direction, false);
            UnityEngine.Object.Destroy(actor.gameObject);
        }
    }
}

public static partial class AudioCaptureTests
{
    private const string FreezeShatterEvent = "Play_OBJ_crystal_shatter_01";
    private static bool freezeDeathFixtureInstalled;

    private static void RunFreezeDeathAudioCases()
    {
        if (!freezeDeathFixtureInstalled)
        {
            var harmony = new Harmony("etgm.audio-freeze-death.tests");
            harmony.Patch(typeof(FreezeDeathClosure).GetMethod("Invoke", Private),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayer.EtgMultiplayerPlugin),
                    "FreezeDeathAudioTranspiler"));
            harmony.Patch(typeof(AkSoundEngine).GetMethod("PostEvent",
                    new Type[] { typeof(string), typeof(UnityEngine.GameObject) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayer.EtgMultiplayerPlugin),
                    "EnemyScriptAudioPrefix"));
            freezeDeathFixtureInstalled = true;
        }

        Test("freeze-death-closure-posts-once-from-player-and-preserves-death", delegate {
            var p = New();
            var manager = new GameManager();
            var player = new PlayerController();
            player.gameObject.name = "PrimaryPlayer";
            manager.PrimaryPlayer = player;
            GameManager.Instance = manager;
            var effect = new GameActorFreezeEffect();
            var actor = new AIActor {
                healthHaver = new HealthHaver { currentDead = true },
                IsFrozen = true,
                FreezeAmount = 1f
            };
            var ownedActorGameObject = actor.gameObject;
            p.FixtureEnemy(17, actor, 2);
            Set(p, "enemyScriptAudioHookInstalled", true);
            var closure = new FreezeDeathClosure { actor = actor, effect = effect };
            bool postedBeforeDeath = false, postedBeforeDestroy = false, crystalsBeforePost = false;
            AkSoundEngine.during = delegate {
                postedBeforeDeath = actor.forceDeathCalls == 0;
                postedBeforeDestroy = ownedActorGameObject != null && !ownedActorGameObject.destroyed;
                crystalsBeforePost = effect.destroyedCrystals == 1 && actor.FreezeAmount == 1f;
            };
            closure.Invoke(default(UnityEngine.Vector2));

            Require(AkSoundEngine.calls == 1 && AkSoundEngine.lastName == FreezeShatterEvent);
            Require(ReferenceEquals(AkSoundEngine.lastEmitter, player.gameObject));
            Require(postedBeforeDeath && postedBeforeDestroy && crystalsBeforePost);
            Require(effect.destroyedCrystals == 1 && actor.forceDeathCalls == 1
                && !actor.forceDeathAllowCorpse && ownedActorGameObject.destroyed);
            Require(EtgMultiplayer.EtgMultiplayerPlugin.EnemyScriptAudioCaptured == 0L);

            Array history = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(history.Length == 1);
            Require((byte)Value(history, 0, "site") == 3);
            Require((string)Value(history, 0, "eventName") == FreezeShatterEvent);
            Require((bool)Value(history, 0, "terminalAtCapture"));
            Require(ReferenceEquals(Value(history, 0, "source"), actor));
            Require(ReferenceEquals(Value(history, 0, "emitter"), player.gameObject));
            object owner = Value(history, 0, "owner");
            Require((int)owner.GetType().GetField("id").GetValue(owner) == 17);
            Require(ReferenceEquals(owner.GetType().GetField("actor").GetValue(owner), actor));
        });

        Test("freeze-death-not-frozen-does-not-post-or-capture", delegate {
            var p = New();
            var manager = new GameManager();
            var player = new PlayerController();
            manager.PrimaryPlayer = player;
            GameManager.Instance = manager;
            var effect = new GameActorFreezeEffect();
            var actor = new AIActor {
                healthHaver = new HealthHaver { currentDead = true },
                IsFrozen = false
            };
            p.FixtureEnemy(17, actor, 2);
            Set(p, "enemyScriptAudioHookInstalled", true);
            var closure = new FreezeDeathClosure { actor = actor, effect = effect };
            closure.Invoke(default(UnityEngine.Vector2));
            Require(AkSoundEngine.calls == 0 && effect.destroyedCrystals == 0
                && actor.forceDeathCalls == 0 && !actor.gameObject.destroyed);
            Require(Copy(p).Length == 0
                && ((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 0);
        });

        Test("freeze-death-signature-keeps-actor-without-force-death-or-destroy", delegate {
            var p = New();
            var manager = new GameManager();
            var player = new PlayerController();
            manager.PrimaryPlayer = player;
            GameManager.Instance = manager;
            var effect = new GameActorFreezeEffect { vanishOnDeath = false };
            var actor = new AIActor {
                healthHaver = new HealthHaver { currentDead = true },
                IsFrozen = true,
                FreezeAmount = 1f
            };
            p.FixtureEnemy(17, actor, 2);
            Set(p, "enemyScriptAudioHookInstalled", true);
            var closure = new FreezeDeathClosure { actor = actor, effect = effect };
            closure.Invoke(default(UnityEngine.Vector2));
            Require(AkSoundEngine.calls == 1 && actor.forceDeathCalls == 0
                && !actor.gameObject.destroyed);
            Array history = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(history.Length == 1 && (bool)Value(history, 0, "terminalAtCapture"));
        });

        Test("freeze-death-terminal-survives-actor-and-reaches-frame", delegate {
            var h = New();
            h.FixturePeer(1, false);
            var c = Client();
            Open(h, c);
            var manager = new GameManager();
            var player = new PlayerController();
            manager.PrimaryPlayer = player;
            GameManager.Instance = manager;
            var actor = new AIActor {
                healthHaver = new HealthHaver { currentDead = true },
                IsFrozen = true,
                FreezeAmount = 1f
            };
            h.FixtureEnemy(17, actor, 2);
            Set(h, "enemyScriptAudioHookInstalled", true);
            var closure = new FreezeDeathClosure {
                actor = actor,
                effect = new GameActorFreezeEffect()
            };
            closure.Invoke(default(UnityEngine.Vector2));
            h.FixtureRemoveEnemy(17);
            actor.destroyed = true;

            Array history = (Array)Invoke(h, "CopyAuthoredAudioEnemyObservations");
            Require(history.Length == 1 && (bool)Value(history, 0, "terminalAtCapture"));
            object owner = Value(history, 0, "owner");
            object lease = owner.GetType().GetField("lease").GetValue(owner);
            object state = owner.GetType().GetField("state").GetValue(owner);
            Require(ReferenceEquals(lease, state.GetType().GetField("authoredAudioLease").GetValue(state)));

            Pump(h, 1);
            Require(h.fixtureSent.Count == 1);
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame frame;
            Require(EtgMultiplayer.AuthoredAudioDeliveryWire.TryRead(h.fixtureSent[0],
                EtgMultiplayer.AudioFixtureProtocol.Revision, out frame));
            Require(frame.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event);
            Require(frame.Site == 3 && frame.Name == FreezeShatterEvent && frame.OwnerId == 17);
            Require(frame.CaptureSequence == 1);
            Require((int)Member(Get(h, "authoredAudioJournal"), "Count") == 0);
        });

        Test("freeze-death-live-capture-keeps-original-scope-and-leases", delegate {
            var p = New();
            var manager = new GameManager();
            var player = new PlayerController();
            manager.PrimaryPlayer = player;
            GameManager.Instance = manager;
            var actor = new AIActor {
                healthHaver = new HealthHaver(),
                IsFrozen = true,
                FreezeAmount = 1f
            };
            p.FixtureEnemy(17, actor, 2);
            Set(p, "enemyScriptAudioHookInstalled", true);
            var closure = new FreezeDeathClosure {
                actor = actor,
                effect = new GameActorFreezeEffect()
            };
            closure.Invoke(default(UnityEngine.Vector2));

            Array before = Copy(p);
            Require(before.Length == 1 && !(bool)Value(before, 0, "terminalAtCapture"));
            object owner = Value(before, 0, "owner");
            object emitterOwner = Value(before, 0, "emitterOwner");
            object state = owner.GetType().GetField("state").GetValue(owner);
            object ownerLease = owner.GetType().GetField("lease").GetValue(owner);
            object emitterLease = emitterOwner.GetType().GetField("lease").GetValue(emitterOwner);
            object emitterLeaseNow = emitterOwner.GetType().GetField("tracker").GetValue(emitterOwner)
                .GetType().GetProperty("CurrentLease", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(emitterOwner.GetType().GetField("tracker").GetValue(emitterOwner), null);
            Require(ReferenceEquals(ownerLease, state.GetType().GetField("authoredAudioLease").GetValue(state)));
            Require(ReferenceEquals(emitterLease, emitterLeaseNow));
            Require((int)Value(before, 0, "floor") == 2
                && (uint)Value(before, 0, "epoch") == 7u
                && (Guid)Value(before, 0, "wire") == (Guid)Get(p, "wireSessionId"));
            Require(ReferenceEquals(Value(before, 0, "emitter"), player.gameObject));
            Require((int)owner.GetType().GetField("floor").GetValue(owner) == 2);

            p.FixtureRemoveEnemy(17);
            actor.destroyed = true;
            Require(((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 0);
            Array after = Copy(p);
            Require(after.Length == 1 && !(bool)Value(after, 0, "terminalAtCapture"));
            object ownerAfter = Value(after, 0, "owner");
            object emitterOwnerAfter = Value(after, 0, "emitterOwner");
            Require(ReferenceEquals(ownerAfter.GetType().GetField("lease").GetValue(ownerAfter), ownerLease));
            Require(ReferenceEquals(emitterOwnerAfter.GetType().GetField("lease").GetValue(emitterOwnerAfter),
                emitterLease));
            Require((string)Value(after, 0, "eventName") == FreezeShatterEvent);
        });

        foreach (string terminalFence in new[] { "lease", "floor" })
        {
            string fence = terminalFence;
            Test("freeze-death-terminal-" + fence + "-fence", delegate {
                var p = New();
                var manager = new GameManager();
                var player = new PlayerController();
                manager.PrimaryPlayer = player;
                GameManager.Instance = manager;
                var actor = new AIActor {
                    healthHaver = new HealthHaver { currentDead = true },
                    IsFrozen = true,
                    FreezeAmount = 1f
                };
                p.FixtureEnemy(17, actor, 2);
                Set(p, "enemyScriptAudioHookInstalled", true);
                var closure = new FreezeDeathClosure {
                    actor = actor,
                    effect = new GameActorFreezeEffect()
                };
                closure.Invoke(default(UnityEngine.Vector2));
                p.FixtureRemoveEnemy(17);
                actor.destroyed = true;
                Require(((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 1);
                if (fence == "lease")
                {
                    object owner = Value(Copy(p), 0, "owner");
                    object state = owner.GetType().GetField("state").GetValue(owner);
                    state.GetType().GetField("authoredAudioLease").SetValue(state, new object());
                }
                else Set(p, "hostFloorCounter", 3);
                Require(((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 0);
            });
        }

        Test("freeze-death-site3-playback-uses-primary-player-and-owns-proxy-end", delegate {
            var h = New();
            h.FixturePeer(1, false);
            var c = Client();
            Open(h, c);
            var manager = new GameManager();
            var player = new PlayerController();
            manager.PrimaryPlayer = player;
            GameManager.Instance = manager;
            var actor = new AIActor {
                healthHaver = new HealthHaver { currentDead = true },
                IsFrozen = true,
                FreezeAmount = 1f
            };
            h.FixtureEnemy(17, actor, 2);
            Set(h, "enemyScriptAudioHookInstalled", true);
            var closure = new FreezeDeathClosure {
                actor = actor,
                effect = new GameActorFreezeEffect()
            };
            closure.Invoke(default(UnityEngine.Vector2));
            h.FixtureRemoveEnemy(17);
            actor.destroyed = true;

            Pump(h, 1);
            Require(h.fixtureSent.Count == 1);
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame eventFrame;
            Require(EtgMultiplayer.AuthoredAudioDeliveryWire.TryRead(h.fixtureSent[0],
                EtgMultiplayer.AudioFixtureProtocol.Revision, out eventFrame));
            Require(eventFrame.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event
                && eventFrame.Site == 3 && eventFrame.Name == FreezeShatterEvent);

            AkSoundEngine.ResetPlaybackFixture();
            Feed(c, h.fixtureSent[0]);
            Pump(c, 1);
            Require(AkSoundEngine.calls == 1 && ReferenceEquals(AkSoundEngine.lastEmitter, player.gameObject));
            Require(AkSoundEngine.registered.Count == 1);
            var proxy = AkSoundEngine.registered[0];
            Require(proxy != null && !ReferenceEquals(proxy, player.gameObject));
            Require(c.fixtureSent.Count > 0);
            Ack(h, c.fixtureSent[c.fixtureSent.Count - 1], 1);
            h.fixtureSent.Clear();
            c.fixtureSent.Clear();

            Pump(h, 2);
            Require(h.fixtureSent.Count == 1);
            EtgMultiplayer.AuthoredAudioDeliveryWire.Frame endFrame;
            Require(EtgMultiplayer.AuthoredAudioDeliveryWire.TryRead(h.fixtureSent[0],
                EtgMultiplayer.AudioFixtureProtocol.Revision, out endFrame));
            Require(endFrame.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.End
                && endFrame.EmitterLease == eventFrame.EmitterLease);

            Feed(c, h.fixtureSent[0]);
            Pump(c, 2);
            Require(AkSoundEngine.calls == 1);
            Require(AkSoundEngine.stopped.Count == 1 && ReferenceEquals(AkSoundEngine.stopped[0], proxy));
            Require(AkSoundEngine.unregistered.Count == 1
                && ReferenceEquals(AkSoundEngine.unregistered[0], proxy));
            Require(proxy == null && player.gameObject != null && !player.gameObject.destroyed);
            Require(LiveEmitters(c) == 0 && Inbox(c) == 0);
        });

        for (int site = 1; site <= 2; site++)
        {
            int nativeSite = site;
            Test("freeze-death-legacy-shatter-site-" + nativeSite + "-stays-on-client-proxy", delegate {
                var h = New();
                h.FixturePeer(1, false);
                var c = Client();
                Open(h, c);
                var manager = new GameManager();
                var player = new PlayerController();
                manager.PrimaryPlayer = player;
                GameManager.Instance = manager;
                var actor = new AIActor { healthHaver = new HealthHaver() };
                h.FixtureEnemy(18, actor, 2);
                var clip = new tk2dSpriteAnimationClip();
                clip.frames[0].eventInfo = "crystal_shatter";
                clip.frames[0].eventAudio = FreezeShatterEvent;
                clip.frames[0].triggerEvent = 1;
                var animator = new tk2dSpriteAnimator {
                    aiActor = actor,
                    CurrentClip = clip,
                    audio = clip.frames[0].eventAudio
                };
                Play(animator, nativeSite);
                Require(AkSoundEngine.calls == 1
                    && ReferenceEquals(AkSoundEngine.lastEmitter, animator.emitter));
                Pump(h, 1);
                Require(h.fixtureSent.Count == 1);
                EtgMultiplayer.AuthoredAudioDeliveryWire.Frame legacy;
                Require(EtgMultiplayer.AuthoredAudioDeliveryWire.TryRead(h.fixtureSent[0],
                    EtgMultiplayer.AudioFixtureProtocol.Revision, out legacy));
                Require(legacy.Kind == EtgMultiplayer.AuthoredAudioDeliveryWire.Event
                    && legacy.Site == nativeSite && legacy.Name == FreezeShatterEvent);
                Array captured = Copy(h);
                Require(captured.Length == 1 && !(bool)Value(captured, 0, "terminalAtCapture"));

                AkSoundEngine.ResetPlaybackFixture();
                Feed(c, h.fixtureSent[0]);
                Pump(c, 1);
                Require(AkSoundEngine.calls == 1);
                Require(ReferenceEquals(AkSoundEngine.lastEmitter, AkSoundEngine.registered[0]));
                Require(!ReferenceEquals(AkSoundEngine.lastEmitter, player.gameObject));
            });
        }

        Test("freeze-death-transpiler-synthesizes-actor-site3-stack", delegate {
            var body = new List<CodeInstruction>();
            body.Add(new CodeInstruction(OpCodes.Ldstr, FreezeShatterEvent));
            body.Add(new CodeInstruction(OpCodes.Ldnull));
            var native = new CodeInstruction(OpCodes.Call,
                typeof(AkSoundEngine).GetMethod("PostEvent",
                    new Type[] { typeof(string), typeof(UnityEngine.GameObject) }));
            var dynamic = new DynamicMethod("freeze-labels", typeof(void), Type.EmptyTypes);
            Label label = dynamic.GetILGenerator().DefineLabel();
            native.labels.Add(label);
            native.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            body.Add(native);
            body.Add(new CodeInstruction(OpCodes.Pop));

            MethodInfo closure = typeof(FreezeDeathClosure).GetMethod("Invoke", Private);
            var changed = new List<CodeInstruction>(
                EtgMultiplayer.EtgMultiplayerPlugin.FreezeDeathAudioTranspiler(body, closure));
            Require(changed.Count == 7);
            Require(changed[0].opcode == OpCodes.Ldstr && (string)changed[0].operand == FreezeShatterEvent);
            Require(changed[1].opcode == OpCodes.Ldnull);
            Require(changed[2].opcode == OpCodes.Ldarg_0);
            Require(changed[3].opcode == OpCodes.Ldfld
                && Equals(changed[3].operand, typeof(FreezeDeathClosure).GetField("actor")));
            Require(changed[4].opcode == OpCodes.Ldc_I4_3);
            Require(changed[5].opcode == OpCodes.Call
                && Equals(changed[5].operand, Plugin.GetMethod("PostAuthoredAudio",
                    BindingFlags.Public | BindingFlags.Static)));
            Require(changed[6].opcode == OpCodes.Pop);
            Require(changed[2].labels.Count == 1 && changed[2].labels[0].Equals(label));
            Require(changed[2].blocks.Count == 1
                && changed[2].blocks[0].blockType == ExceptionBlockType.BeginExceptionBlock);
            Require(Equals(native.operand, typeof(AkSoundEngine).GetMethod("PostEvent",
                new Type[] { typeof(string), typeof(UnityEngine.GameObject) })));
        });
    }
}
#endif
