using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Boss death sequences (BulletKing/Blobulord/Helicopter/TankTreader/…)
        // use ManualDeathHandling: the generic death chain never runs and a
        // dedicated death controller stages a multi-phase show (death clip ->
        // serial explosions -> final big explosion).  The controller is a
        // serialized component on the enemy prefab, so the client's frozen
        // replica carries it - including its VFX prefab references.  The host
        // marks boss deaths in the remove packet; the client then simply
        // invokes the controller's own death coroutine on the replica, which
        // replays the full native show without any per-boss protocol.
        private const byte DeathFlagsBoss = 0x01;

        // EnemyRemove gains one flag byte per removed id: [flags].
        private static readonly MethodInfo BossDeathCoroutine = AccessTools.Method(
            typeof(BulletKingDeathController), "OnDeathExplosionsCR");
        private static readonly FieldInfo ControllerExplosions = AccessTools.Field(
            typeof(BulletKingDeathController), "explosionVfx");

        private long bossDeathShows;

        // Host side: does this dying enemy stage its own death show?
        private static bool HasManualDeathShow(AIActor actor)
        {
            if (actor == null || actor.healthHaver == null) return false;
            // #111 Convict Past: BossFinalConvictDeathController deliberately does NOT set
            // ManualDeathHandling (BossFinalConvictDeathController.cs:5-8). It only subscribes
            // OnPreDeath and forwards the boss transform to ConvictPastController.OnBossKilled, while
            // HealthHaver's ordinary death chain still runs. Admitting it here is what tells the
            // client "this end stages the ending", and the dedicated branch below replays it; the
            // actor's own health chain is unaffected because this flag is only a dispatch decision.
            if (actor.GetComponent("BossFinalConvictDeathController") != null) return true;
            if (!actor.healthHaver.ManualDeathHandling) return false;
            // Companion/self-destruct enemies also use the flag but their
            // handlers are behavioral, not shows; only dedicated death
            // controllers stage shows.
            return actor.GetComponent("BulletKingDeathController") != null
                || actor.GetComponent("BlobulordDeathController") != null
                || actor.GetComponent("HelicopterDeathController") != null
                || actor.GetComponent("TankTreaderDeathController") != null
                || actor.GetComponent("BunkerBossDeathController") != null
                || actor.GetComponent("GunonDeathController") != null
                || actor.GetComponent("MeduziDeathController") != null
                || actor.GetComponent("BossFinalGuideDeathController") != null
                || actor.GetComponent("DemonWallDeathController") != null
                || actor.GetComponent("GiantPowderSkullDeathController") != null
                || actor.GetComponent("InfinilichDeathController") != null;
        }

        // R5 (plan 8.5.4, E02): a boss presentation is a retiring visual like any
        // other, so it must be reclaimed on every exit - including the two paths the
        // old code left hanging: a replica whose prefab carries no death controller
        // (or a controller without a recognisable entry) kept its frozen body
        // forever.  The show itself is staged over several phases, so the watchdog
        // bound is generous but finite, and it is the only thing that can destroy a
        // body the show forgot.
        private const float BossShowDeadlineSeconds = 6f;

        private void ReplayBossDeathShow(EnemyState st)
        {
            ObserveOldKingReplay(st);
            if (st == null || st.actor == null)
            {
                retiringVisuals.Dispose(0, RetiringVisualReason.MissingEntry, Time.unscaledTime);
                return;
            }
            AIActor actor = st.actor;
            int token = actor.gameObject != null ? actor.gameObject.GetInstanceID() : 0;
            if (!retiringVisuals.Begin(token, Time.unscaledTime))
            {
                // A duplicate terminal must not leak a second boss body.
                if (actor.gameObject != null) UnityEngine.Object.Destroy(actor.gameObject);
                return;
            }
            Component controller = null;
            try
            {
                // Locate the death controller the prefab shipped.
                foreach (Component candidate in actor.GetComponents<Component>())
                {
                    if (candidate == null) continue;
                    string name = candidate.GetType().Name;
                    if (name.EndsWith("DeathController")) { controller = candidate; break; }
                }
                if (controller == null)
                {
                    // No visual entry at all: the body is reclaimed immediately
                    // instead of waiting for a show that cannot come (E02).
                    LogBoth("boss death show: no controller on " + st.guid + "; reclaiming the replica");
                    RetireBossBody(actor, token, RetiringVisualReason.MissingEntry);
                    return;
                }

                // HealthHaver.ManualDeathHandling must be true for the native
                // end-of-sequence logic (FinalizeDeath etc.) not to fight the
                // show; the replica's frozen animator gets one last job.
                if (actor.healthHaver != null) actor.healthHaver.ManualDeathHandling = true;

                // #77 子弹王：它的原生 show 要推进作者级 King Sprite（0xAD 镜像把它藏了），
                // 再由同一棵子树例化王座与死亡灯光。进入控制器之前把这套动画器还给原生链路。
                PrepareBulletKingNativeDeathShow(actor, controller, st);

                // Gunon's 14.9-second native show must not inherit the old six-second cutoff.
                // Drive its original enumerator on the plugin so native body destruction cannot
                // silently kill the watchdog and leak the retiring-visual token.
                if (controller.GetType().Name == "GunonDeathController")
                {
                    ReplayGunonDeathShow(actor, controller, token);
                    return;
                }

                // Meduzi's native OnBossDeath starts HandlePostDeathExplosionCR, which destroys
                // the body immediately when the replica's disabled animator cannot enter the
                // "death" clip.  The client therefore saw the show start and the body disappear
                // in the same frame.  Stage the same authored clips here, but wait for the death
                // clip and then invoke the original Shatter() before releasing the body.
                if (controller.GetType().Name == "MeduziDeathController")
                {
                    ReplayMeduziDeathShow(actor, controller, token);
                    return;
                }

                // M4 (#98/#102): the generic reflection entry below is NOT safe for a death
                // controller whose OnBossDeath also runs the next-stage director. Refuse it and
                // reclaim the body instead of entering it. Whitelisting them (M1) before this
                // guard would hand the client a director that rewrites its own players' state.
                // #110 Hunter Past: the authored chain ends in GuidePastController.OnBossKilled,
                // which writes KILLED_PAST and moves the local players. The dedicated replay keeps
                // the death show and native HandleBossKilled visuals, but fences its three persistent
                // writes and never runs the companion-damaging OnBossDeath on this replica.
                if (controller.GetType().Name == "BossFinalGuideDeathController")
                {
                    ReplayGuideDeathShow(actor, controller, token);
                    return;
                }
                // #111 Convict Past: the controller has no death show of its own; its entire
                // OnBossDeath is `ConvictPastController.OnBossKilled(bossTransform)`, and that
                // ending (Baldo, car, exhaust, headlights, drive-off, credits) is the authored
                // presentation. Name it explicitly because HealthHaver.ManualDeathHandling is false
                // here, so the generic reflection entry below would never find an entry method.
                if (controller.GetType().Name == "BossFinalConvictDeathController")
                {
                    ReplayConvictDeathShow(actor, controller, token);
                    return;
                }
                if (DeathDirectorUnsafeOnReplica(controller.GetType().Name))
                {
                    RefuseBossDeathDirector(actor, controller, token);
                    return;
                }

                // Fire the controller's staged entry: most use OnPreDeath
                // (private, invoked by HealthHaver); find any zero-arg void
                // method or coroutine named like the death entry.
                foreach (MethodInfo method in controller.GetType().GetMethods(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (method.DeclaringType == typeof(object)
                        || method.DeclaringType == typeof(MonoBehaviour)
                        || method.DeclaringType.FullName.StartsWith("Brave.")
                        || (method.Name != "OnBossDeath" && method.Name != "OnDeath"
                            && method.Name != "StartDeathSequence")) continue;
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length > 1) continue;
                    object[] args = parameters.Length == 1
                        ? new object[] { Vector2.up } : new object[0];
                    object result = method.Invoke(controller, args);
                    bossDeathShows++;
                    LogBoth("boss death show started via " + controller.GetType().Name
                        + "." + method.Name);
                    if (result is IEnumerator)
                        actor.StartCoroutine((IEnumerator)result);
                    // The show's staging may or may not destroy the frozen replica;
                    // the watchdog makes the release unconditional and records which
                    // of the two happened.
                    // The native show destroys the actor. A coroutine on that actor would die with
                    // it before reaching RetireBossBody, leaving its ledger token active forever.
                    // The persistent plugin owns only the watchdog, not the authored show.
                    StartCoroutine(WatchBossDeathShow(actor, token));
                    return;
                }
                LogBoth("boss death show: no death entry on " + controller.GetType().Name
                    + "; reclaiming the replica");
                RetireBossBody(actor, token, RetiringVisualReason.MissingEntry);
            }
            catch (Exception e)
            {
                LogBoth("boss death show failed: guid=" + st.guid
                    + " controller=" + (controller == null ? "missing" : controller.GetType().FullName)
                    + " token=" + token + " exception=" + e);
                // An exception in the show path is an exit too: release the body and
                // record it, never leave the presentation pinned.
                RetireBossBody(actor, token, RetiringVisualReason.MissingEntry);
            }
        }

        private void ReplayMeduziDeathShow(AIActor actor, Component controller, int token)
        {
            // The shatter path also destroys its owner; keep the replay and its retirement on the
            // persistent plugin so the final ledger release cannot be cancelled with that object.
            StartCoroutine(ReplayMeduziDeathShowRoutine(actor, controller, token));
        }

        // ------------------------------------------------------------------ M4
        private long bossDeathDirectorRefusals;

        // M4 (#98/#102): a death controller whose OnBossDeath also runs the next-stage director
        // must never be entered on a replica. Two known cases, both read from the decompiled
        // source rather than assumed:
        //   * HelicopterDeathController.OnBossDeath (:29-33) starts HandleBigExplosionsCR, whose
        //     tail calls Dungeon.StartCoroutine(HandleFlightPitfall()). That routine writes
        //     LevelToLoadOnPitfall="tt_forge" onto GameManager.AllPlayers of THIS process and then
        //     ForceFall()s any local player standing over a pit (:106-133).
        //   * MegalichDeathController.OnBossDeath (:63-71) starts OnDeathCR, which ForceStop()s
        //     the challenge, calls MegalichIntroDoer.BlockPitTiles, and then gives every local
        //     player the "lich transition" input override while moving them into LichRoom03
        //     (:104-170). That is the P2->P3 director, not a death show.
        // Neither is a visual replay, so the safe action is to refuse and reclaim the body, not to
        // approximate the show with a different coroutine (those still read the replica's
        // specRigidbody and the controller's private m_isDestroyed, so a substitute can silently
        // produce a frozen corpse instead).
        private static bool DeathDirectorUnsafeOnReplica(string controllerName)
        {
            return controllerName == "HelicopterDeathController"
                || controllerName == "MegalichDeathController";
        }

        private void RefuseBossDeathDirector(AIActor actor, Component controller, int token)
        {
            bossDeathDirectorRefusals++;
            LogBoth("boss death director refused on replica: controller=" + controller.GetType().Name
                + " refusals=" + bossDeathDirectorRefusals
                + " reason=OnBossDeath-also-runs-the-next-stage-director; reclaiming the replica");
            RetireBossBody(actor, token, RetiringVisualReason.MissingEntry);
        }

        private IEnumerator ReplayMeduziDeathShowRoutine(AIActor actor, Component controller, int token)
        {
            bool deathStarted = false;
            try
            {
                if (actor.aiAnimator != null) actor.aiAnimator.enabled = true;
                if (actor.spriteAnimator != null) actor.spriteAnimator.enabled = true;
                if (actor.aiAnimator != null) deathStarted = actor.aiAnimator.PlayUntilCancelled("death");
                if (!deathStarted && actor.spriteAnimator != null) actor.spriteAnimator.Play("death");
            }
            catch (Exception error)
            {
                LogBoth("meduzi client death show: could not start death clip: " + error.Message);
            }
            LogBoth("meduzi client death show: started=" + (deathStarted ? 1 : 0));
            bool deathSeen = false;
            float startedAt = Time.unscaledTime;
            while (actor != null && actor.gameObject != null && Time.unscaledTime - startedAt < BossShowDeadlineSeconds)
            {
                tk2dSpriteAnimator animator = actor.aiAnimator == null
                    ? null : actor.aiAnimator.spriteAnimator;
                if (animator == null) animator = actor.spriteAnimator;
                string clip = "-";
                try
                {
                    if (animator != null && animator.CurrentClip != null) clip = animator.CurrentClip.name;
                }
                catch (Exception) { }
                if (clip == "death" || clip == "die") deathSeen = true;
                else if (deathSeen) break;
                // Meduzi's authored clip is `die`, not `death`, and its final frame stops
                // naturally (`die_010`, Playing=false).  Shatter then, instead of burning the
                // six-second watchdog while the corpse freezes.
                if (deathSeen && animator != null && !animator.Playing) break;
                else if (!deathSeen && Time.unscaledTime - startedAt > 2f) break;
                yield return null;
            }
            if (actor == null || actor.gameObject == null)
            {
                RetireBossBody(actor, token, RetiringVisualReason.ClipDone);
                yield break;
            }
            bool shattered = false;
            try
            {
                MethodInfo shatter = controller.GetType().GetMethod("Shatter",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (shatter != null)
                {
                    shatter.Invoke(controller, null);
                    shattered = true;
                }
            }
            catch (Exception error)
            {
                LogBoth("meduzi client death show: Shatter failed: " + error.Message);
            }
            LogBoth("meduzi client death show: deathSeen=" + (deathSeen ? 1 : 0)
                + " shattered=" + (shattered ? 1 : 0));
            float burstUntil = Time.unscaledTime + .75f;
            while (Time.unscaledTime < burstUntil && actor != null && actor.gameObject != null)
                yield return null;
            RetireBossBody(actor, token, RetiringVisualReason.ClipDone);
        }

        private IEnumerator WatchBossDeathShow(AIActor actor, int token)
        {
            GameObject body = actor == null ? null : actor.gameObject;
            float elapsed = 0f;
            while (elapsed < BossShowDeadlineSeconds && body != null)
            {
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            // A show that freed its own body released the presentation the good way;
            // one that did not is taken down by the fixed deadline (plan 8.5.4:
            // missing resource, exception and timeout all call the same dispose).
            RetireBossBody(actor, token, body == null ? RetiringVisualReason.ClipDone
                : RetiringVisualReason.Timeout);
        }

        private void RetireBossBody(AIActor actor, int token, RetiringVisualReason reason)
        {
            ObserveOldKingRetireEntry(token);
            DropBossActorVisual(EnemyIdOfInstance(token));
            // #77 N4 证据：原生 show 是否真的产出了王座/死亡灯光，以及子动画器是否被:57 隐藏。
            LogBulletKingNativeShow(token, reason);
            if (actor != null && actor.gameObject != null)
                try { UnityEngine.Object.Destroy(actor.gameObject); } catch { }
            retiringVisuals.Dispose(token, reason, Time.unscaledTime);
            ObserveOldKingRetired(token, reason);
        }
    }
}
