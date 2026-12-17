using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Clients do not run native AI, so an enemy's authoritative death
        // arrives as a plain REMOVE packet: without help the frozen replica
        // just vanishes.  Replay the native death sequence before destroying
        // the replica, mirroring HealthHaver's own chain:
        //   1. the enemy's deathEffect and burning embers,
        //   2. the sprite animator plays the real death clip
        //      (overrideDeathAnimation -> directional death -> die_N),
        //   3. after the clip completes, OnCorpseVFX and the corpse presentation.
        private const float DeathFxLifetime = 2.2f;
        private const string DeathFxDisplacerGuid = "45192ff6d6cb43ed8f1a874ab6bef316";
        private const float DeathFxSinkPerSecond = 0.55f;
        // R10.3 (plan 13.4): the presentation's own timeline bound.  The native chain ends the body when
        // the death clip's *own* animation completes, so the wait is that clip's length plus a slack for
        // the hand-off - with an absolute ceiling so a bogus clip length can never hang the coroutine.
        private const float DeathTimelineSlack = 0.5f;
        private const float DeathTimelineCeiling = 6f;
        private const string CorpseShadowShader = "Brave/LitTk2dCustomFalloffTiltedCutoutFastPixelShadow";
        private const string CorpseShadowPaletteShader = "Brave/LitTk2dCustomFalloffTiltedCutoutFastPixelShadowPalette";
        private bool corpseShadersPrewarmed;
        private readonly List<GameObject> deathFxCorpses = new List<GameObject>();
        // Why a corpse was not presented, counted by cause: a claim that says "this end presented the
        // corpse the authority left" must be able to tell a wrong policy from a missing sprite.
        private long deathFxCorpseSkips, deathFxCorpseBodyMissing, deathFxCorpseRendererMissing;
        private long deathFxCorpsesBuilt;
        // R10.3 (plan 13.4.1): the clip this end's presentation really resolved for the last death, by
        // name.  The cause branch's claim is that the timeline the authority's own chain selected is the
        // one this end played, and a play *count* cannot tell one clip from another.
        private string deathLastClipName = "none";
        // Which native variant that clip belongs to, read from the body's own `FreezeOnDeath` names: the
        // ordinary directional death, the freeze branch, the shatter branch or the quick shatter.  The
        // receiving side has no variant selection today, so this reports what it really did.
        private string deathLastVariant = "normal";
        // Why a variant timeline could not be presented, and how often each one was: a claim that says
        // "this end ran the authority's own variant" must be able to tell a missing clip from a missing
        // controller.
        private long deathVariantFreezePlays, deathVariantShatterPlays, deathVariantQuickShatterPlays;
        private long deathVariantClipMissing, deathVariantControllerMissing;
        // R10.3 (plan 13.5 ice row, "fragments/VFX"): the freeze family's own VFX is the part of its
        // timeline this build really has - the body's `FreezeOnDeath.shatterVfx` - so it is spawned here
        // on the receiving end and counted, with the two reasons it could not be.
        private long deathShatterVfxSpawned, deathShatterVfxMissing;
        private sealed class DeathFxState
        {
            // R10/R11（§11.86）：死亡粒子那两条通道各自的"真的做了 / 为什么没做"。
            public long deathEffectSpawned, deathEffectMissing;
            public long deathEmberBursts, deathEmberBurstsSkipped;
            // 仅保留旧 FourPlayerLifecycleScenario 反射字段；不作为现役原生 Trigger stream 的验收证据。
            public long deathExplosionFlagsSeen, deathExplosionVfxSpawned, deathExplosionVfxMissing;
        }

        private readonly DeathFxState deathFxState = new DeathFxState();
        private string deathLastVariantVfx = "none";
        // R10.3 (plan 13.5 dissolve row): the shader timeline the receiving end really ran, its endpoint,
        // and the two reasons it could not run it.  `lastValue` is kept because the body itself is gone by
        // the time a run reads its facts.
        private long deathDissolvePlays, deathDissolveMissing;
        private float deathDissolveLastValue = -1f;
        // What the descriptor asked this end to present, kept apart from what it really presented.
        private string deathVariantWanted = "none";
        private long deathFxReplays, deathFxAnimations;
        // The profile's own accounting: which path resolved the clip, and whether the timeline ended on the
        // clip's own end or on its bound.  These are read as evidence; the assertion is the body itself.
        private long deathDirectionalPlays, deathAnglePlays, deathLegacyPlays;
        // 无描述符（丢包）时按尸体自身朝向解析成功的次数，以及那一次走的是哪条路径
        // （`directional` = 游戏方向表选的 clip；`by-angle` = 角度表；`override` = 本体指定）。
        private long deathFacingPlays;
        private string deathLastFallbackPath = "-";
        private long deathTimelineClipDone, deathTimelineTimeouts;
        // R5 (plan 8.5.4/8.6, E01/E02): the presentation's lifecycle accounting and
        // its terminal->disposed latency.  The ledger is Unity-free so every exit
        // path (clip done, missing entry, timeout, floor change, disconnect) is
        // offline-tested, and the gauge can never go negative or stay stuck.
        private readonly RetiringVisualLedger retiringVisuals = new RetiringVisualLedger();
        // The other two R5 metrics of plan 8.6: spawnReceived -> renderer/colliderReady
        // and terminalReceived -> collisionOff (the harm-end target is "within two
        // frames of receipt", so the collision number is the handler's own work).
        private float enemySpawnToReadyMs, enemySpawnToReadyMaxMs;
        private float terminalToCollisionOffMs, terminalToCollisionOffMaxMs;
        // The token of the presentation this coroutine owns: the *instance id* of the
        // native body, never just the wire id, so an entity that is handed the same
        // id after a floor change can never be destroyed by an old presentation (E02).
        private struct PendingEnemyDeathVisual
        {
            public EnemyState state;
            public EnemyDeathDescriptor? descriptor;
        }
        private readonly Queue<PendingEnemyDeathVisual> pendingEnemyDeathVisuals = new Queue<PendingEnemyDeathVisual>();
        private sealed class EnemyDeathPlayback
        {
            public GameObject body;
            public IEnumerator routine;
        }
        private readonly Dictionary<int, EnemyDeathPlayback> activeEnemyDeaths =
            new Dictionary<int, EnemyDeathPlayback>();

        private void QueueEnemyDeathVisuals(EnemyState state, EnemyDeathDescriptor? descriptor)
        {
            pendingEnemyDeathVisuals.Enqueue(new PendingEnemyDeathVisual { state = state, descriptor = descriptor });
        }

        private void TickEnemyDeathPresentations()
        {
            while (pendingEnemyDeathVisuals.Count != 0)
            {
                PendingEnemyDeathVisual pending = pendingEnemyDeathVisuals.Dequeue();
                ReplayEnemyDeathVisuals(pending.state, pending.descriptor);
            }
        }

        private void ReplayEnemyDeathVisuals(EnemyState st, EnemyDeathDescriptor? descriptor)
        {
            if (st == null || st.actor == null || st.actor.gameObject == null)
            {
                // Nothing to retire: recorded as an explicit disposal reason instead
                // of a silently skipped visual.
                retiringVisuals.Dispose(0, RetiringVisualReason.MissingEntry, Time.unscaledTime);
                return;
            }
            AIActor actor = st.actor;
            int token = actor.gameObject.GetInstanceID();
            if (!retiringVisuals.Begin(token, Time.unscaledTime)) return;
            try
            {
                if (st.replica != null && st.replica.rootPlayback != null) st.replica.rootPlayback.Restore();
                ReplayPendingDyingPosition(st.wireId);
                bool displacerImage = IsDisplacerImage(st, actor) || (descriptor.HasValue
                    && (descriptor.Value.flags & EnemyDeathProfiles.FlagDisplacerImage) != 0);
                if (st.guid == DeathFxDisplacerGuid)
                {
                    Material displacerMaterial = OwnedPresentationMaterial.Get(actor.renderer);
                    if (displacerMaterial != null) displacerMaterial.SetFloat("_DisplacerFade", 0f);
                    actor.sprite.usesOverrideMaterial = false;
                    if (!displacerImage)
                    {
                        actor.SetOutlines(value: true);
                        tk2dSprite[] outlines = SpriteOutlineManager.GetOutlineSprites(actor.sprite);
                        if (outlines.Length != 0 && outlines[0] != null)
                        {
                            Material outline = OwnedPresentationMaterial.Get(outlines[0].renderer);
                            if (outline != null)
                            {
                                outline.SetColor("_OverrideColor", new UnityEngine.Color(0f, 11f, 33f, 1f));
                                outline.EnableKeyword("EXCLUDE_INTERIOR");
                                outline.DisableKeyword("INCLUDE_INTERIOR");
                            }
                        }
                    }
                    if (actor.ShadowObject != null)
                    {
                        tk2dSprite shadow = actor.ShadowObject.GetComponent<tk2dSprite>();
                        if (shadow != null)
                        {
                            UnityEngine.Color shadowColor = shadow.color;
                            shadowColor.a = 1f;
                            shadow.color = shadowColor;
                        }
                    }
                }
                deathFxReplays++;
                // R10/R11（用户报告「怪物死亡的一些粒子特效，在非主机客户端似乎还不会渲染」）：
                // 原生死亡还有两条粒子通道没带过来，这里各补一次**纯表现**的原生调用：
                //   1. `HealthHaver.deathEffect` —— 每只敌人自己的死亡特效预制体
                //      （`decompiled/HealthHaver.cs:877-879`，在 `Die` 里 `SpawnManager.SpawnVFX`）；
                //   2. 燃烧死亡的火星爆发 —— `GameActorFireEffect.DestroyFlames` 在 HP<=0 时按身体
                //      碰撞盒面积发 `EMBERS_SWIRLING`（`decompiled/GameActorFireEffect.cs:149-157`）。
                // 判据用**粒子数**读，不按名字扫场景：火花池挂在全局对象上（§11.86 实测）。
                PresentDeathParticles(actor, descriptor);
                // Explosions have a separate actual-native-trigger visual stream.
                // Do not replay the old inferred death flag (it missed PreDeath and
                // default resources, guessed canceled events and duplicated chains).
                if (descriptor.HasValue) deathDescriptorsApplied++;
                EnemyDeathPlayback playback = new EnemyDeathPlayback { body = actor.gameObject };
                playback.routine = PlayDeathAnimationThenCorpse(actor, st.guid, token, descriptor,
                    st.wireId, displacerImage);
                activeEnemyDeaths.Add(token, playback);
                StartCoroutine(playback.routine);
            }
            catch (Exception e)
            {
                LogBoth("death fx replay failed: " + e.Message);
                activeEnemyDeaths.Remove(token);
                if (actor != null && actor.gameObject != null) UnityEngine.Object.Destroy(actor.gameObject);
                retiringVisuals.Dispose(token, RetiringVisualReason.MissingEntry, Time.unscaledTime);
            }
        }

        private static bool IsDisplacerImage(EnemyState state, AIActor actor)
        {
            return state != null && state.guid == DeathFxDisplacerGuid
                && (state.displacerImage || (actor != null && actor.GetComponent<DisplacedImageController>() != null));
        }

        // 死亡的两条粒子通道（R10/R11，用户报告）。都用**本端自己的**预制体/参数，走原生同一串调用；
        // 位置与方向由本端自己的 `UnityEngine.Random` 决定，所以不是逐像素一致（原生本身就是随机的）。
        private void PresentDeathParticles(AIActor actor, EnemyDeathDescriptor? descriptor)
        {
            if (actor == null) { deathFxState.deathEffectMissing++; return; }
            try
            {
                if (actor.healthHaver != null && actor.healthHaver.deathEffect != null)
                {
                    SpawnManager.SpawnVFX(actor.healthHaver.deathEffect, actor.transform.position,
                        Quaternion.identity);
                    deathFxState.deathEffectSpawned++;
                }
                else deathFxState.deathEffectMissing++;
            }
            catch (Exception) { deathFxState.deathEffectMissing++; }
            // 燃烧死亡的火星爆发：描述符里的状态字节说这一具死的时候在烧（权威端那条链真的跑过
            // `DestroyFlames`），这里按同一公式补一次。
            bool burning = descriptor.HasValue
                && (descriptor.Value.causeFlags & EnemyDeathProfiles.StatusBurning) != 0;
            if (!burning || GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.HIGH)
            { deathFxState.deathEmberBurstsSkipped++; return; }
            try
            {
                SpeculativeRigidbody body = actor.specRigidbody;
                if (body == null || body.HitboxPixelCollider == null) { deathFxState.deathEmberBurstsSkipped++; return; }
                Vector2 bottomLeft = body.HitboxPixelCollider.UnitBottomLeft;
                Vector2 topRight = body.HitboxPixelCollider.UnitTopRight;
                float area = (topRight.x - bottomLeft.x) * (topRight.y - bottomLeft.y);
                GlobalSparksDoer.DoRandomParticleBurst(Mathf.Max(1, (int)(75f * area)), bottomLeft,
                    topRight, new Vector3(1f, 1f, 0f), 120f, 0.75f, null, null, null,
                    GlobalSparksDoer.SparksType.EMBERS_SWIRLING);
                deathFxState.deathEmberBursts++;
            }
            catch (Exception) { deathFxState.deathEmberBurstsSkipped++; }
        }

        // Runs the native death clip on the (frozen but still renderable)
        // replica body, then swaps in the sinking corpse clone.  The replica's
        // animator was disabled at spawn; we re-enable it for this one clip.
        private IEnumerator PlayDeathAnimationThenCorpse(AIActor actor, string guid, int token,
            EnemyDeathDescriptor? descriptor, ushort entityId, bool displacerImage)
        {
            tk2dBaseSprite body = null;
            try { body = actor.sprite; } catch { }
            tk2dSpriteAnimator animator = null;
            try { animator = actor.GetComponent<tk2dSpriteAnimator>(); } catch { }
            if (animator == null && actor.gameObject != null)
                animator = actor.GetComponentInChildren<tk2dSpriteAnimator>();
            tk2dSpriteAnimationClip clip = null;
            bool clipPlayed = false;
            // The dissolve variant is a shader timeline, not a clip: the authority's erase path dissolves
            // the body, so no end may show an ordinary death animation for it.
            bool dissolve = descriptor.HasValue
                && descriptor.Value.variant == EnemyDeathProfiles.VariantDissolve;
            // The timeline's own outcome, read below by the single disposal: the clip's animation finished
            // (the native chain's own end condition) or the bound was reached instead.
            bool timelineFinished = false;
            bool waited = false;
            GameObject bodyKeeper = actor.gameObject;
            float elapsed = 0f;
            tk2dSprite displacerShadow = displacerImage && actor.ShadowObject != null
                ? actor.ShadowObject.GetComponent<tk2dSprite>() : null;
            float displacerShadowStartAlpha = displacerShadow != null ? displacerShadow.color.a : 1f;
            // Re-enable the animator first: the clip the profile resolves is played through this
            // component, and a disabled component would hold its first frame forever.
            if (body != null && animator != null)
                try { animator.enabled = true; } catch { }
            if (dissolve)
            {
                bool ran = false;
                float reached = -1f;
                IEnumerator dissolveTimeline = DissolveTimeline(actor, delegate(bool ok, float value)
                {
                    ran = ok;
                    reached = value;
                });
                while (dissolveTimeline.MoveNext())
                {
                    waited = true;
                    yield return dissolveTimeline.Current;
                }
                deathDissolveLastValue = reached;
                if (ran) deathDissolvePlays++; else deathDissolveMissing++;
                timelineFinished = ran;
            }
            else if (descriptor.HasValue)
            {
                // The authority's own decision, re-run here in the native order with its own inputs.
                HealthHaver health = null;
                try { health = actor.healthHaver; } catch { }
                bool played = false, directional = false;
                string path = "none";
                clip = EnemyDeathProfiles.Resolve(actor, health, animator, descriptor.Value.angle,
                    out played, out directional, out path, descriptor.Value.flags);
                // R10.3 (plan 13.4.1 / 13.5): the variant the authority's own chain ran wins over the
                // ordinary directional clip - the freeze family plays the body's own freeze/shatter
                // animation, which is the timeline the authority played too.
                if (descriptor.Value.variant != EnemyDeathProfiles.VariantNormal)
                {
                    SpawnVariantVfx(actor, descriptor.Value.variant);
                    tk2dSpriteAnimationClip variantClip = VariantClip(actor, animator,
                        descriptor.Value.variant);
                    if (variantClip != null)
                    {
                        clip = variantClip;
                        directional = false;
                        path = "variant";
                        if (descriptor.Value.variant == EnemyDeathProfiles.VariantFreeze)
                            deathVariantFreezePlays++;
                        else if (descriptor.Value.variant == EnemyDeathProfiles.VariantShatter)
                            deathVariantShatterPlays++;
                        else deathVariantQuickShatterPlays++;
                    }
                }
                if (clip != null && (clip.frames == null || clip.frames.Length == 0)) clip = null;
                deathLastClipName = clip != null ? clip.name : "none";
                // The variant is read from the clip that really plays: a descriptor that asked for the
                // freeze timeline but whose clip this body cannot resolve must not be reported as if the
                // timeline had been presented.  What was *asked* for is a separate fact.
                deathLastVariant = descriptor.Value.variant == EnemyDeathProfiles.VariantNormal
                    ? "normal" : DeathVariantOf(actor, clip);
                deathVariantWanted = EnemyDeathProfiles.VariantName(descriptor.Value.variant);
                if (directional) deathDirectionalPlays++;
                else if (path == "by-angle") deathAnglePlays++;
                else deathLegacyPlays++;
                if (clip != null && !clipPlayed)
                {
                    try { animator.Play(clip); clipPlayed = true; } catch { }
                }
            }
            else
            {
                // No descriptor (a lost death packet, or a terminal for an entity whose death the
                // authority never saw): the legacy order is all that is left, and it is counted as such.
                //
                // 第 27 轮续⑭（2026-09-21）：legacy 顺序里第 3 条是 `health.GetDeathClip(22.5f)` —— **写死的
                // 22.5°**（`FindDeathClip`），对多方向敌人必然挑到错误方向的 clip；而带描述符时用的是
                // `Resolve(...)`：先让游戏自己的方向表选（`aiAnimator.PlayUntilCancelled("death")`），再用
                // `GetDeathClip(angle + 22.5)`。这里改成**同一条 Resolve**，角度由尸体**自己的朝向**反推
                // （`FacingFor(angle) = angle + 180` ⇒ `angle = facing + 180`，代回去正好还原原朝向，
                // 因此不会改动这具尸体的朝向），最后才落到 `die`/`death` 名字。
                byte fallbackAngle = EnemyDeathProfiles.AngleUnknown;
                try
                {
                    float facing = actor.FacingDirection;
                    if (!float.IsNaN(facing) && !float.IsInfinity(facing))
                        fallbackAngle = EnemyDeathProfiles.QuantiseAngle(
                            BraveMathCollege.ClampAngle360(facing + 180f));
                }
                catch { }
                HealthHaver fallbackHealth = null;
                try { fallbackHealth = actor.healthHaver; } catch { }
                bool fallbackPlayed = false, fallbackDirectional = false;
                string fallbackPath = "none";
                clip = EnemyDeathProfiles.Resolve(actor, fallbackHealth, animator, fallbackAngle,
                    out fallbackPlayed, out fallbackDirectional, out fallbackPath);
                if (clip == null) clip = FindDeathClip(actor, animator);
                if (clip != null && (clip.frames == null || clip.frames.Length == 0)) clip = null;
                deathLastClipName = clip != null ? clip.name : "none";
                deathLastVariant = DeathVariantOf(actor, clip);
                if (fallbackPath == "directional" || fallbackPath == "by-angle" || fallbackPath == "override")
                    deathFacingPlays++;
                else deathLegacyPlays++;
                deathLastFallbackPath = fallbackPath;
                if (clip != null && !fallbackPlayed)
                    try { animator.Play(clip); clipPlayed = true; } catch { }
                else if (clip != null) clipPlayed = true;
            }
            if (clip != null && clipPlayed) deathFxAnimations++;
            if (clip != null && animator != null)
            {
                // The timeline is the clip's own length: the native body is finalized by
                // `DeathAnimationComplete`, i.e. when this clip finishes - not by a fixed wait.  The end is
                // read after a Once clip finishes displaying its last frame. Other wrap modes retain
                // their last-frame hand-off. The ceiling bounds a clip that does not finish.
                float clipLength = 0f;
                try { clipLength = clip.BaseClipLength; } catch { }
                float deadline = Mathf.Min(clipLength + DeathTimelineSlack, DeathTimelineCeiling);
                bool finished = false;
                while (elapsed < deadline && bodyKeeper != null)
                {
                    elapsed += BraveTime.DeltaTime;
                    try
                    {
                        if (animator == null) break;
                        if (displacerShadow != null && actor.aiAnimator != null)
                        {
                            UnityEngine.Color shadowColor = displacerShadow.color;
                            shadowColor.a = displacerShadowStartAlpha * (1f - actor.aiAnimator.CurrentClipProgress);
                            displacerShadow.color = shadowColor;
                        }
                        if (!animator.IsPlaying(clip) || (clip.wrapMode != tk2dSpriteAnimationClip.WrapMode.Once
                            && animator.CurrentFrame >= clip.frames.Length - 1))
                        { finished = true; break; }
                    }
                    catch { }
                    waited = true;
                    yield return null;
                }
                timelineFinished = finished;
                if (finished) deathTimelineClipDone++;
                else deathTimelineTimeouts++;
                // Freeze on the final frame.
                try { if (animator != null) animator.enabled = false; } catch { }
            }

            if (!waited) yield return null;
            if (bodyKeeper == null)
            {
                activeEnemyDeaths.Remove(token);
                retiringVisuals.Dispose(token, RetiringVisualReason.MissingEntry, Time.unscaledTime);
                yield break;
            }

            // R10.3 (plan 13.4.6): the authority's own chain registered a real corpse in
            // `StaticReferenceManager.AllCorpses`, so this end builds the *same native object* through
            // the same native entry the game uses - a kickable, eatable corpse instead of a clone.
            if (!dissolve && (timelineFinished || clip == null) && actor != null && !actor.StealthDeath
                && actor.OnCorpseVFX != null && actor.specRigidbody != null)
                actor.OnCorpseVFX.SpawnAtPosition(actor.specRigidbody.GetUnitCenter(ColliderType.HitBox),
                    0f, null, Vector2.zero, Vector2.zero);
            if (!dissolve && (timelineFinished || clip == null) && actor != null)
                PresentBlackPhantomDeath(actor, descriptor);
            bool nativeCorpse = descriptor.HasValue
                && descriptor.Value.corpsePolicy == EnemyDeathProfiles.CorpseAuthoritative;
            bool nativeBuilt = nativeCorpse && BuildNativeCorpse(actor, body, guid, entityId, descriptor);
            // A corpse this end could not build natively (no prefab / spawn refused) keeps the previous
            // visual-only clone instead of leaving the receiver with nothing.
            bool corpseWanted = !nativeBuilt && (!descriptor.HasValue
                || descriptor.Value.corpsePolicy == EnemyDeathProfiles.CorpseVisualOnly
                || descriptor.Value.corpsePolicy == EnemyDeathProfiles.CorpseAuthoritative);
            if (!corpseWanted && !nativeBuilt) deathFxCorpseSkips++;
            else if (corpseWanted && body == null) deathFxCorpseBodyMissing++;
            else if (corpseWanted && body.renderer == null) deathFxCorpseRendererMissing++;
            if (corpseWanted && body != null && body.renderer != null)
            {
                GameObject corpse = null;
                try
                {
                    corpse = new GameObject("EtgmDeathFx_" + guid);
                    corpse.transform.position = actor.transform.position;
                    tk2dBaseSprite clone = corpse.AddComponent<tk2dSprite>();
                    clone.SetSprite(body.Collection, body.spriteId);
                    clone.FlipX = body.FlipX;
                    if (body.renderer != null)
                    {
                        OwnedPresentationMaterial.Copy(clone.renderer, body.renderer.sharedMaterial);
                        clone.HeightOffGround = body.HeightOffGround;
                        clone.IsPerpendicular = false;
                        clone.UpdateZDepth();
                    }
                    deathFxCorpses.Add(corpse);
                    deathFxCorpsesBuilt++;
                    StartCoroutine(FadeDeathFxCorpse(corpse));
                }
                catch (Exception e)
                {
                    LogBoth("death corpse clone failed: " + e.Message);
                    if (corpse != null) UnityEngine.Object.Destroy(corpse);
                }
            }
            if (bodyKeeper != null)
                try { UnityEngine.Object.Destroy(bodyKeeper); } catch { }
            activeEnemyDeaths.Remove(token);
            // One idempotent release on every exit path: the clip ended, there was no
            // visual entry to play (no body/animator/clip), or the wait ran into the
            // fixed bound.  A body that a *different* instance now owns is never
            // touched - the token only records this coroutine's own object.
            retiringVisuals.Dispose(token, bodyKeeper == null || body == null || animator == null
                || clip == null ? RetiringVisualReason.MissingEntry
                : (timelineFinished ? RetiringVisualReason.ClipDone
                    : RetiringVisualReason.Timeout), Time.unscaledTime);
        }

        // The authority's own chain left a corpse that the game registers and corpse gameplay reads.
        // This end builds the same native object through the native steps `AIActor.ForceDeath` runs
        // (decompiled 3039-3080): `SpawnManager.SpawnDebris(CorpseObject, position, identity)` ->
        // `DebrisObject.IsCorpse = true` -> `StaticReferenceManager.AllCorpses.Add` ->
        // `CorpseSpawnController.Init(actor)` -> the sprite/material this end was already drawing.
        // The corpse is a *world* object from here on: it is not put on the fading-clone list, because
        // the native corpse owns its own lifetime (decay, pits, kicks) exactly as on the authority.
        private bool BuildNativeCorpse(AIActor actor, tk2dBaseSprite body, string guid, ushort entityId,
            EnemyDeathDescriptor? descriptor)
        {
            if (actor == null || actor.CorpseObject == null)
            {
                deathFxCorpseNoPrefab++;
                return false;
            }
            GameObject corpse = null;
            try
            {
                corpse = SpawnManager.SpawnDebris(actor.CorpseObject, actor.transform.position,
                    Quaternion.identity);
            }
            catch (Exception e)
            {
                LogBoth("native corpse spawn failed: " + e.Message);
                return false;
            }
            if (corpse == null)
            {
                deathFxCorpseNoPrefab++;
                return false;
            }
            corpse.name = "EtgmCorpse_" + guid;
            DebrisObject debris = corpse.GetComponent<DebrisObject>();
            try
            {
                if (debris != null)
                {
                    debris.IsCorpse = true;
                    if (PassiveItem.IsFlagSetAtAll(typeof(CorpseExplodeActiveItem)))
                        debris.Priority = EphemeralObject.EphemeralPriority.Critical;
                }
            }
            catch (Exception) { }
            try
            {
                if (!StaticReferenceManager.AllCorpses.Contains(corpse))
                    StaticReferenceManager.AllCorpses.Add(corpse);
            }
            catch (Exception) { }
            CorpseSpawnController controller = corpse.GetComponent<CorpseSpawnController>();
            try
            {
                if (controller != null) controller.Init(actor);
            }
            catch (Exception) { }
            tk2dSprite sprite = corpse.GetComponent<tk2dSprite>();
            if (controller != null && sprite != null && body != null)
                OwnedPresentationMaterial.PreserveBorrowedMaterial(body.renderer, sprite.renderer);
            bool fade = true;
            if (controller == null && sprite != null && body != null)
            {
                try
                {
                    sprite.SetSprite(body.Collection, body.spriteId);
                    sprite.FlipX = body.FlipX;
                    sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
                }
                catch (Exception) { }
                try
                {
                    if (body.renderer != null)
                    {
                        Material source = body.renderer.sharedMaterial;
                        bool palette = actor.optionalPalette != null;
                        bool tint = descriptor.HasValue
                            && (descriptor.Value.tintFlags & EnemyDeathProfiles.TintDeathTint) != 0;
                        if (actor.CorpseShadow)
                        {
                            if (tint)
                            {
                                Material material = OwnedPresentationMaterial.Copy(sprite.renderer, source, true);
                                if (material != null && material.HasProperty("_OverrideColor"))
                                {
                                    material.SetColor("_OverrideColor", descriptor.Value.deathTint);
                                    if ((descriptor.Value.flags & DeathFlagEffectTint) != 0)
                                    {
                                        material.SetFloat("_ValueMaximum", .6f);
                                        material.SetFloat("_ValueMinimum", .2f);
                                        if (!palette && material.shader.name.Contains("PixelShadow"))
                                            material.shader = ShaderCache.Acquire("Brave/LitCutoutUber");
                                    }
                                    material.DisableKeyword("BRIGHTNESS_CLAMP_OFF");
                                    material.EnableKeyword("BRIGHTNESS_CLAMP_ON");
                                    material.DisableKeyword("EMISSIVE_ON");
                                    material.EnableKeyword("EMISSIVE_OFF");
                                    fade = false;
                                    deathCorpseTintApplied++;
                                }
                                else deathCorpseTintMissing++;
                            }
                            else
                            {
                                Material material = OwnedPresentationMaterial.Get(sprite.renderer, true);
                                material.shader = ShaderCache.Acquire(palette ? CorpseShadowPaletteShader : CorpseShadowShader);
                                if (palette)
                                {
                                    material.SetTexture("_MainTex", source.GetTexture("_MainTex"));
                                    material.SetTexture("_PaletteTex", source.GetTexture("_PaletteTex"));
                                }
                            }
                        }
                        else if (palette) OwnedPresentationMaterial.Copy(sprite.renderer, source, true);
                    }
                    sprite.IsPerpendicular = false;
                    sprite.HeightOffGround = -1f;
                    sprite.UpdateZDepth();
                }
                catch (Exception) { }
                TransferNativeCorpseShadow(actor, corpse);
            }
            if (debris != null)
            {
                Vector2 direction = Vector2.zero;
                if (descriptor.HasValue && descriptor.Value.angle != EnemyDeathProfiles.AngleUnknown
                    && (descriptor.Value.flags & DeathFlagZeroCorpseDirection) == 0)
                {
                    float radians = EnemyDeathProfiles.AngleOf(descriptor.Value.angle) * Mathf.Deg2Rad;
                    direction = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                }
                debris.Trigger(direction, .1f);
                if (fade) debris.FadeToOverrideColor(new Color(0, 0, 0, .6f), .25f);
                debris.AssignFinalWorldDepth(-1.25f);
            }
            deathFxCorpsesBuilt++;
            deathFxNativeCorpses++;
            corpseObjects.Add(corpse);
            // 在原生 Trigger 之后登记：早到的位置在此对齐跟随体并清除初速。
            RegisterCorpseFollower(entityId, corpse);
            return true;
        }

        private static void TransferNativeCorpseShadow(AIActor actor, GameObject corpse)
        {
            // AIActor.ForceDeath transfers the existing shadow, not a prefab copy.
            if (actor != null && corpse != null && corpse.GetComponent<tk2dSprite>() != null
                && actor.TransferShadowToCorpse && actor.ShadowObject != null)
                actor.ShadowObject.transform.parent = corpse.transform;
        }

        // 本端建出来的原生尸体（session/场景清理时要一起收，和产品自己创建别的对象一样）。
        private readonly List<GameObject> corpseObjects = new List<GameObject>();
        private long deathFxNativeCorpses;
        private long deathFxCorpseNoPrefab;
        // R10.3（计划 13.5「火死」行）：权威端送来的死亡色有没有真的落到尸体材质上。
        private long deathCorpseTintApplied, deathCorpseTintMissing;

        private void ReleaseNativeCorpses(string reason)
        {
            if (corpseObjects.Count == 0) return;
            for (int i = 0; i < corpseObjects.Count; i++)
            {
                GameObject corpse = corpseObjects[i];
                if (corpse == null) continue;
                try { StaticReferenceManager.AllCorpses.Remove(corpse); } catch (Exception) { }
                try { SpawnManager.Despawn(corpse); } catch (Exception) { UnityEngine.Object.Destroy(corpse); }
            }
            int released = corpseObjects.Count;
            corpseObjects.Clear();
            LogBoth("native corpses released (" + reason + "): " + released);
        }

        // The visual half of the body's own dissolve: the shader property its `ShaderProjModifier` names
        // is lerped from that component's start value to its end value over its own lerp time, then the
        // body is released.  Only the component's public parameters are used, and the outcome (did it run,
        // what value it reached) is reported back so a run can read it after the body is gone.
        private IEnumerator DissolveTimeline(AIActor actor, Action<bool, float> report)
        {
            ShaderProjModifier modifier = null;
            try
            {
                if (actor != null && actor.gameObject != null)
                {
                    ShaderProjModifier[] found = actor.gameObject.GetComponentsInChildren<ShaderProjModifier>(true);
                    if (found != null && found.Length > 0) modifier = found[0];
                }
            }
            catch (Exception) { }
            string property = modifier != null ? modifier.ShaderProperty : null;
            if (modifier == null || string.IsNullOrEmpty(property) || !modifier.ProcessProperty)
            {
                if (report != null) report(false, -1f);
                yield break;
            }
            tk2dBaseSprite sprite = null;
            try { sprite = actor.sprite; } catch (Exception) { }
            Material material = null;
            try { material = sprite != null ? OwnedPresentationMaterial.Get(sprite.renderer) : null; }
            catch (Exception) { }
            if (material == null)
            {
                if (report != null) report(false, -1f);
                yield break;
            }
            float from = modifier.StartValue;
            float to = modifier.EndValue;
            float over = Mathf.Max(0.05f, modifier.LerpTime);
            bool color = modifier.ColorAttribute;
            Color fromColor = modifier.StartColor;
            Color toColor = modifier.EndColor;
            float elapsed = 0f;
            float reached = from;
            bool failed = false;
            // The material write is the only part that can throw, so it is the only part inside the try:
            // an iterator cannot yield from a try block that has a catch clause.
            while (elapsed < over && actor != null)
            {
                elapsed += BraveTime.DeltaTime;
                float t = Mathf.Clamp01(elapsed / over);
                try
                {
                    Renderer renderer = sprite != null ? sprite.renderer : null;
                    if (renderer != null && material != renderer.sharedMaterial)
                        material = OwnedPresentationMaterial.Get(renderer);
                    if (renderer == null || material == null) { failed = true; break; }
                    if (color)
                    {
                        Color now = Color.Lerp(fromColor, toColor, t);
                        material.SetColor(property, now);
                        reached = now.a;
                    }
                    else
                    {
                        float now = Mathf.Lerp(from, to, t);
                        material.SetFloat(property, now);
                        reached = now;
                    }
                }
                catch (Exception e)
                {
                    LogBoth("dissolve timeline failed: " + e.Message);
                    failed = true;
                    break;
                }
                yield return null;
            }
            if (report != null) report(!failed, reached);
        }

        // The freeze family's own VFX, taken from the body's own controller and spawned at the death
        // position: this is the shatter burst the native `FreezeOnDeath.DeathVfxTriggered` uses, so both
        // ends use the same prefab object.  The dissolve variant has no VFX of its own here and reports it.
        private void SpawnVariantVfx(AIActor actor, byte variant)
        {
            if (variant != EnemyDeathProfiles.VariantFreeze
                && variant != EnemyDeathProfiles.VariantShatter
                && variant != EnemyDeathProfiles.VariantQuickShatter)
            {
                deathShatterVfxMissing++;
                return;
            }
            if (actor == null || actor.gameObject == null)
            {
                deathShatterVfxMissing++;
                return;
            }
            FreezeOnDeath controller = null;
            try
            {
                FreezeOnDeath[] found = actor.gameObject.GetComponentsInChildren<FreezeOnDeath>(true);
                if (found != null && found.Length > 0) controller = found[0];
            }
            catch (Exception) { }
            GameObject vfx = controller != null ? controller.shatterVfx : null;
            if (vfx == null)
            {
                deathShatterVfxMissing++;
                return;
            }
            try
            {
                Vector3 where = actor.transform.position;
                UnityEngine.Object.Instantiate(vfx, where, Quaternion.identity);
                deathShatterVfxSpawned++;
                deathLastVariantVfx = vfx.name;
            }
            catch (Exception)
            {
                deathShatterVfxMissing++;
            }
        }

        // The clip the body's own `FreezeOnDeath` controller names for a variant.  The names come from the
        // same prefab the authority ran, so this is the game's own data on both ends; a body without the
        // controller (or without that clip) reports why instead of playing something else silently.
        private tk2dSpriteAnimationClip VariantClip(AIActor actor, tk2dSpriteAnimator animator, byte variant)
        {
            if (actor == null || actor.gameObject == null || animator == null)
            {
                deathVariantControllerMissing++;
                return null;
            }
            FreezeOnDeath controller = null;
            try
            {
                FreezeOnDeath[] found = actor.gameObject.GetComponentsInChildren<FreezeOnDeath>(true);
                if (found != null && found.Length > 0) controller = found[0];
            }
            catch (Exception) { }
            if (controller == null)
            {
                deathVariantControllerMissing++;
                return null;
            }
            string wanted = variant == EnemyDeathProfiles.VariantFreeze ? controller.deathFreezeAnim
                : variant == EnemyDeathProfiles.VariantShatter ? controller.deathShatterAnim
                : controller.deathInstantShatterAnim;
            if (variant == EnemyDeathProfiles.VariantDissolve || string.IsNullOrEmpty(wanted))
            {
                deathVariantClipMissing++;
                return null;
            }
            tk2dSpriteAnimationClip clip = null;
            try { clip = animator.GetClipByName(wanted); } catch (Exception) { }
            if (clip == null) deathVariantClipMissing++;
            return clip;
        }

        // The variant a resolved clip belongs to, in the game's own terms: `FreezeOnDeath` carries the
        // three branch animations by name, and the body's own component is what decides which name is
        // the freeze branch at all.
        private static string DeathVariantOf(AIActor actor, tk2dSpriteAnimationClip clip)
        {
            if (clip == null || string.IsNullOrEmpty(clip.name) || actor == null) return "normal";
            FreezeOnDeath controller = null;
            try
            {
                if (actor.gameObject != null)
                {
                    FreezeOnDeath[] found = actor.gameObject.GetComponentsInChildren<FreezeOnDeath>(true);
                    if (found != null && found.Length > 0) controller = found[0];
                }
            }
            catch (Exception) { }
            if (controller == null) return "normal";
            if (clip.name == controller.deathFreezeAnim) return "freeze";
            if (clip.name == controller.deathShatterAnim) return "shatter";
            if (clip.name == controller.deathInstantShatterAnim) return "quickshatter";
            return "normal";
        }

        // HealthHaver's own selection order for enemy death clips.
        private tk2dSpriteAnimationClip FindDeathClip(AIActor actor, tk2dSpriteAnimator animator)
        {
            if (animator == null || animator.Library == null || animator.Library.clips == null)
                return null;
            HealthHaver health = actor.healthHaver;
            if (health != null && !string.IsNullOrEmpty(health.overrideDeathAnimation))
            {
                tk2dSpriteAnimationClip custom = animator.GetClipByName(health.overrideDeathAnimation);
                if (custom != null) return custom;
            }
            if (actor.aiAnimator != null && actor.aiAnimator.HasDirectionalAnimation("death"))
            {
                tk2dSpriteAnimationClip directional = animator.GetClipByName("death");
                if (directional != null) return directional;
            }
            if (health != null)
            {
                tk2dSpriteAnimationClip byAngle = health.GetDeathClip(22.5f);
                if (byAngle != null) return byAngle;
            }
            tk2dSpriteAnimationClip fallback = animator.GetClipByName("die");
            return fallback;
        }

        private IEnumerator FadeDeathFxCorpse(GameObject corpse)
        {
            Transform body = corpse.transform;
            Color tint = Color.black;
            float elapsed = 0f;
            tk2dBaseSprite sprite = corpse.GetComponent<tk2dBaseSprite>();
            while (corpse != null && elapsed < DeathFxLifetime)
            {
                elapsed += BraveTime.DeltaTime;
                // sink below the floor and fade to transparent
                body.position = body.position + Vector3.down
                    * (DeathFxSinkPerSecond * BraveTime.DeltaTime);
                if (sprite != null)
                {
                    tint.a = Mathf.Clamp01(1f - elapsed / DeathFxLifetime);
                    sprite.color = new Color(0.1f, 0.1f, 0.1f, tint.a);
                }
                yield return null;
            }
            if (corpse != null)
            {
                deathFxCorpses.Remove(corpse);
                UnityEngine.Object.Destroy(corpse);
            }
        }

        private void PrewarmCorpseShaders()
        {
            ShaderCache.Acquire(CorpseShadowShader);
            ShaderCache.Acquire(CorpseShadowPaletteShader);
            corpseShadersPrewarmed = true;
        }

        private void ClearDeathFx()
        {
            corpseShadersPrewarmed = false;
            pendingDeathDescriptors.Clear();
            while (pendingEnemyDeathVisuals.Count != 0)
            {
                EnemyState state = pendingEnemyDeathVisuals.Dequeue().state;
                if (state != null && state.actor != null) UnityEngine.Object.Destroy(state.actor.gameObject);
            }
            foreach (EnemyDeathPlayback playback in activeEnemyDeaths.Values)
            {
                StopCoroutine(playback.routine);
                if (playback.body != null) UnityEngine.Object.Destroy(playback.body);
            }
            activeEnemyDeaths.Clear();
            // Stopped Bullet King watchdogs never reach RetireBossBody to release their component references.
            bulletKingNativeShows.Clear();
            for (int i = 0; i < deathFxCorpses.Count; i++)
                if (deathFxCorpses[i] != null)
                    try { UnityEngine.Object.Destroy(deathFxCorpses[i]); } catch { }
            deathFxCorpses.Clear();
            // 本端建出来的原生尸体跟着会话/换层一起收（它们自己也有原生寿命，但换层时不能留下）。
            ReleaseNativeCorpses("death fx cleared");
            // Floor/epoch change and disconnect: whatever presentation was still
            // running is released here, with the reason recorded, so the gauge can
            // never stay stuck above zero when a coroutine dies with the scene.
            retiringVisuals.ReclaimAll(RetiringVisualReason.Reset, Time.unscaledTime);
        }
    }
}
