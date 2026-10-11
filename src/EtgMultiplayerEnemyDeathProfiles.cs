using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // R10.3 (plan 13.4): what a death *presentation* owes the authority's own chain.
    //
    // The authority already decided everything that matters here when it ran the native chain:
    // `HealthHaver.Die(finalDamageDirection)` picked the clip (the directional death animation, else the
    // direction bucket of `GetDeathClip(angle + 22.5)`) and `DeathAnimationComplete` finalized the body
    // when that clip's own animation finished.  The wire therefore carries the *inputs* of that decision -
    // the damage direction and the killing damage's own types - never a clip name, a strength or an object
    // reference, and every receiving process re-runs the same native order against its own copy of the
    // enemy's library.  A descriptor that never arrives (or a body whose library cannot resolve the clip)
    // degrades to the legacy path and is counted, never silently treated as faithful.
    internal struct EnemyDeathDescriptor
    {
        public int id;
        public byte angle;      // quantised damage direction; AngleUnknown when the host never saw one
        public byte cause;      // (byte)CoreDamageTypes of the killing damage
        public byte category;   // (byte)DamageCategory of the killing damage
        public byte causeFlags; // the victim's own status at death (EnemyDeathProfiles.Status*)
        public byte variant;    // the native death variant the authority's own chain ran
        public byte flags;      // bit0 = the terminal's manual death show, bit1 = a corpse was left
        // R10.3 (plan 13.4.6): the corpse policy of the authority's own chain - see the Corpse*
        // constants.  The wire carries the policy, never a corpse object or its components.
        public byte corpsePolicy;
        // R10.3 (plan 13.5, fire row): the colour the authority's own corpse path wrote onto the
        // corpse (`AIActor.ForceDeath`, decompiled 3085-3125): the victim's `CurrentOverrideColor`,
        // or - when one of its running effects carries `AppliesDeathTint` - that effect's own
        // `DeathTintColor` (a burning body's corpse is ash grey, not fire red).  A receiver cannot
        // derive this from its own copy: a mirrored body has no effects running, so the fact that a
        // death tint applies and which colour it is can only come from the process that ran the chain.
        public byte tintFlags;  // bit0 = a death tint applies to this death's corpse
        public Color deathTint;
        public float receivedAt;
    }

    internal static class EnemyDeathProfiles
    {
        // One byte of angle: 360/256 = 1.40625 degrees per step.  The native bucket is 45 degrees wide and
        // the directional animations are four- or eight-way, so this is far below what any clip can tell
        // apart; the value is a direction, not a precision claim.
        public const byte AngleUnknown = 255;
        public const byte FlagManualShow = 1;
        public const byte FlagCorpse = 2;
        // R10.3 (plan 13.5, explosion row): the victim's own death chain ran an explosion
        // (`OnDeathBehavior`'s `ExplodeOnDeath`).  The wire carries the *fact*, never an ExplosionData
        // or an effect object: every receiving process looks up its own copy of the same prefab's
        // component and presents only that explosion's visual (see PresentDeathExplosion) - no damage,
        // no force, no projectile deletion and no goop, all of which stay the authority's alone.
        public const byte FlagExplosion = 4;

        // The three policies of plan 13.4.6, in the terms the native game itself uses:
        //   * `CorpseNone` - the body went through `AIActor.EraseFromExistence`: it dissolves and the
        //     game registers no corpse, so no end may grow one.
        //   * `CorpseVisualOnly` - any other removal leaves the kickable corpse the game puts in
        //     `StaticReferenceManager.AllCorpses`; receiving ends present it as their own visual, and
        //     no authoritative corpse entity exists on a client.
        //   * `CorpseAuthoritative` - reserved for a later slice (an authority-owned corpse with
        //     replicated kicking/eating); nothing produces it today and no end claims it.
        public const byte CorpseNone = 0;
        public const byte CorpseVisualOnly = 1;
        public const byte CorpseAuthoritative = 2;

        // R10.3 (plan 13.4.1 / 13.5): the *variant* of the death the authority's own chain ran.  The
        // ordinary directional timeline is the default; the freeze family carries the three branch
        // animations of the body's own `FreezeOnDeath`, and the dissolve family is the erase path.
        public const byte VariantNormal = 0;
        public const byte VariantFreeze = 1;
        public const byte VariantShatter = 2;
        public const byte VariantQuickShatter = 3;
        public const byte VariantDissolve = 4;

        // The status the victim carried when it died, from the game's own object (`GameActor.IsFrozen`,
        // its running effects).  A receiving end needs it to present the same variant.
        public const byte StatusFrozen = 1;
        public const byte StatusBurning = 2;
        public const byte StatusPoisoned = 4;

        // R10.3 (plan 13.5, fire row): bit0 of the descriptor's own `tintFlags` - the authority's
        // corpse path really put a colour on this death's corpse, and `deathTint` is that colour.
        public const byte TintDeathTint = 1;

        // One record on the wire: id(2) + angle + cause + category + flags + corpsePolicy +
        // causeFlags + variant + tintFlags + four colour bytes.
        public const int WireRecordSize = 14;

        public static string VariantName(byte variant)
        {
            return variant == VariantFreeze ? "freeze"
                : variant == VariantShatter ? "shatter"
                : variant == VariantQuickShatter ? "quickshatter"
                : variant == VariantDissolve ? "dissolve" : "normal";
        }



        public static string CorpsePolicyName(byte policy)
        {
            return policy == CorpseNone ? "None"
                : policy == CorpseVisualOnly ? "VisualOnly"
                : policy == CorpseAuthoritative ? "Authoritative" : "?" + policy;
        }

        public static byte QuantiseAngle(float degrees)
        {
            float wrapped = BraveMathCollege.ClampAngle360(degrees);
            int step = Mathf.RoundToInt(wrapped / (360f / 256f)) & 255;
            // 255 is the reserved "unknown" value: the widest angle (≈359.3°) folds to 254.
            return step >= AngleUnknown ? (byte)254 : (byte)step;
        }

        public static float AngleOf(byte quantised)
        {
            return quantised * (360f / 256f);
        }

        // The face the native chain would have taken for this damage direction: `Die` sets
        // `FacingDirection = (angle + 180) % 360` before it plays the directional death animation.
        public static float FacingFor(byte quantised)
        {
            return (AngleOf(quantised) + 180f) % 360f;
        }

        // The clip the native chain selects for this body and direction, in the native order:
        //   1. the health haver's own `overrideDeathAnimation`,
        //   2. the directional `death` animation, played through the animator itself so the game's own
        //      direction table resolves it (never a name this profile invented),
        //   3. `HealthHaver.GetDeathClip(angle + 22.5)`, the eight-bucket fallback,
        //   4. the legacy `die`/`death` names.
        // `played` reports whether the clip was already started here (paths 1-3 do it), so the caller only
        // plays what is left to play; `directional` reports which path resolved the clip.
        public static tk2dSpriteAnimationClip Resolve(AIActor actor, HealthHaver health,
            tk2dSpriteAnimator animator, byte angle, out bool played, out bool directional, out string path)
        {
            played = false;
            directional = false;
            path = "none";
            tk2dSpriteAnimationClip clip = null;
            if (actor == null || animator == null) return null;
            if (health != null && !string.IsNullOrEmpty(health.overrideDeathAnimation))
            {
                clip = animator.GetClipByName(health.overrideDeathAnimation);
                if (clip != null)
                {
                    path = "override";
                    try { animator.Play(clip); played = true; } catch { played = false; }
                    return clip;
                }
            }
            bool hasDirectional = false;
            try
            {
                hasDirectional = actor.aiAnimator != null
                    && actor.aiAnimator.HasDirectionalAnimation("death");
            }
            catch { }
            if (hasDirectional && angle != AngleUnknown)
            {
                try
                {
                    if (!actor.aiAnimator.LockFacingDirection)
                    {
                        actor.aiAnimator.LockFacingDirection = true;
                        actor.aiAnimator.FacingDirection = FacingFor(angle);
                    }
                    if (actor.aiAnimator.PlayUntilCancelled("death"))
                    {
                        clip = animator.CurrentClip;
                        if (clip != null)
                        {
                            path = "directional";
                            directional = true;
                            played = true;
                            return clip;
                        }
                    }
                }
                catch { }
            }
            if (health != null && angle != AngleUnknown)
            {
                clip = health.GetDeathClip(BraveMathCollege.ClampAngle360(AngleOf(angle) + 22.5f));
                if (clip != null)
                {
                    path = "by-angle";
                    try { animator.Play(clip); played = true; } catch { played = false; }
                    return clip;
                }
            }
            clip = animator.GetClipByName("die");
            if (clip == null) clip = animator.GetClipByName("death");
            path = clip != null ? "legacy" : "missing";
            return clip;
        }
    }
}
