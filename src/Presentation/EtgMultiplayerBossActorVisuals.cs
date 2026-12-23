using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class BroEnrageVisualReplay
    {
        // #79: the replica deliberately never runs BroController.EnrageCR. Its persistent
        // body/overhead VFX therefore need an explicit authority state; the 0x10 body clip and
        // 0x8B tint already cover the other enrage presentation. Only presentation is replayed:
        // no heal, attack probabilities, movement speed, damage or native enrage coroutine.
        internal sealed class ActorState
        {
            public uint sequence;
            public bool active;
            public float nextSendAt;
            public GameObject body;
            public GameObject overhead;
            public float overheadElapsed;
            public bool overheadPlayed;
            public byte overheadPhase;
            public float overheadClipTime;
            public bool overheadDirty, overheadOut;
            public bool actorBound;
            public GameObject sampledOverhead;
            // 上一次解析到的 `BroController`（没有就是 null）；换实例会重新解析。
            public AIActor broActor;
            public BroController bro;
        }

        internal static ActorState GetOrCreate(Dictionary<int, ActorState> states, int id)
        {
            ActorState state;
            if (!states.TryGetValue(id, out state))
            {
                state = new ActorState();
                states[id] = state;
            }
            return state;
        }

        internal static byte[] Capture(ActorState state, int id, AIActor actor, byte revision)
        {
            BroController bro;
            if (ReferenceEquals(state.broActor, actor))
            {
                bro = state.bro;
            }
            else
            {
                bro = actor.GetComponent<BroController>();
                state.broActor = actor;
                state.bro = bro;
            }
            if (bro == null) return null;
            bool active = false;
            GameObject overhead = null;
            float elapsed = 0f;
            try
            {
                active = bro.m_isEnraged;
                overhead = bro.m_overheadVfxInstance;
                elapsed = bro.m_overheadVfxTimer;
            }
            catch (Exception) { }
            if (overhead != null) state.sampledOverhead = overhead;
            if (!active) state.sampledOverhead = null;
            byte phase = BossActorVisualWire.FaceNone;
            float clipTime = 0f;
            if (state.sampledOverhead != null && state.sampledOverhead.activeInHierarchy)
            {
                tk2dSpriteAnimator animator = state.sampledOverhead.GetComponent<tk2dSpriteAnimator>();
                if (animator != null && animator.Playing && animator.CurrentClip != null)
                {
                    if (animator.CurrentClip.name == "rage_face_vfx_out")
                        phase = BossActorVisualWire.FaceOut;
                    else if (overhead != null && animator.CurrentClip.name == "rage_face_vfx")
                        phase = BossActorVisualWire.FaceHold;
                    if (phase != BossActorVisualWire.FaceNone) clipTime = animator.ClipTimeSeconds;
                }
            }
            if (phase == BossActorVisualWire.FaceNone)
            {
                elapsed = 0f;
                state.sampledOverhead = null;
            }
            bool transition = state.active != active || state.overheadPhase != phase;
            if (!transition && Time.unscaledTime < state.nextSendAt) return null;
            if (transition || state.overheadElapsed != elapsed || state.overheadClipTime != clipTime)
            {
                state.active = active;
                state.overheadPhase = phase;
                state.overheadElapsed = elapsed;
                state.overheadClipTime = clipTime;
                if (++state.sequence == 0) state.sequence++;
            }
            if (state.sequence == 0) return null;
            state.nextSendAt = Time.unscaledTime + (active ? 0.5f : 2f);
            return BossActorVisualWire.Build(BossActorVisualWire.BroEnrage,
                active, (ushort)id, state.sequence, revision, phase, elapsed, clipTime);
        }

        internal static bool Accept(ActorState state, uint sequence, byte[] data)
        {
            if (state.sequence != 0 && (int)(sequence - state.sequence) <= 0) return false;
            state.sequence = sequence;
            state.active = BossActorVisualWire.IsActive(data);
            byte phase = BossActorVisualWire.ReadFacePhase(data);
            if (state.overhead == null && phase != BossActorVisualWire.FaceNone)
            {
                state.overheadPlayed = false;
                state.overheadOut = false;
            }
            state.overheadPhase = phase;
            state.overheadElapsed = BossActorVisualWire.ReadFaceElapsed(data);
            state.overheadClipTime = BossActorVisualWire.ReadFaceClipTime(data);
            state.overheadDirty = true;
            return true;
        }

        internal static bool AdvanceFace(ActorState state)
        {
            bool updateOverhead = state.overheadDirty;
            state.overheadDirty = false;
            if (state.active && state.overheadPhase != BossActorVisualWire.FaceNone && !updateOverhead)
            {
                state.overheadElapsed += BraveTime.DeltaTime;
                state.overheadClipTime += BraveTime.DeltaTime;
                if (state.overheadPhase == BossActorVisualWire.FaceHold && state.overheadElapsed > 1.5f)
                {
                    state.overheadPhase = BossActorVisualWire.FaceOut;
                    state.overheadClipTime = 0f;
                    updateOverhead = true;
                }
            }
            return updateOverhead;
        }

        // A valid packet can precede the first binding. Once bound, a missing actor
        // releases its effects; the plugin removes the sequence only if the ID is gone.
        internal static bool ReleaseMissingOrInactive(ActorState state)
        {
            if (!state.actorBound && state.active) return false;
            if (state.body != null || state.overhead != null || state.active) DropObjects(state);
            return true;
        }

        internal static void Apply(ActorState state, int id, AIActor actor, bool updateOverhead,
            IEtgDiagnosticsSink diagnostics, ref long bodySpawned, ref long overheadSpawned)
        {
            state.actorBound = true;
            BroController bro = actor.GetComponent<BroController>();
            if (bro == null) return;
            try
            {
                if (state.body == null && bro.enrageVfx != null && bro.enrageVfxTransform != null)
                {
                    GameObject instance = SpawnManager.SpawnVFX(bro.enrageVfx,
                        bro.enrageVfxTransform.position, Quaternion.identity);
                    tk2dBaseSprite sprite = instance == null ? null : instance.GetComponent<tk2dBaseSprite>();
                    if (sprite != null)
                    {
                        sprite.transform.parent = bro.enrageVfxTransform;
                        sprite.HeightOffGround = 0.5f;
                        actor.sprite.AttachRenderer(sprite);
                        state.body = instance;
                        bodySpawned++;
                        diagnostics.LogBoth("BOSS-ACTOR-VISUAL body id=" + id + " instance=" + instance.GetInstanceID()
                            + " name=" + instance.name);
                    }
                    else if (instance != null) UnityEngine.Object.Destroy(instance);
                }
                if (state.overheadPhase == BossActorVisualWire.FaceOut && !state.overheadPlayed && bro.overheadVfx != null)
                {
                    tk2dSpriteAnimator prefabAnimator = bro.overheadVfx.GetComponent<tk2dSpriteAnimator>();
                    tk2dSpriteAnimationClip outClip = prefabAnimator.GetClipByName("rage_face_vfx_out");
                    if (state.overheadClipTime >= outClip.BaseClipLength)
                        state.overheadPhase = BossActorVisualWire.FaceNone;
                }
                if (state.overheadPhase == BossActorVisualWire.FaceNone
                    || state.overheadOut && state.overheadPhase != BossActorVisualWire.FaceOut)
                {
                    if (state.overhead != null) UnityEngine.Object.Destroy(state.overhead);
                    state.overhead = null;
                    state.overheadOut = false;
                    state.overheadPlayed = false;
                }
                if (state.overheadPhase != BossActorVisualWire.FaceNone
                    && state.overhead == null && !state.overheadPlayed && bro.overheadVfx != null)
                {
                    state.overhead = actor.PlayEffectOnActor(bro.overheadVfx,
                        new Vector3(0f, 1.375f, 0f), true, true);
                    state.overheadPlayed = true;
                    updateOverhead = true;
                    overheadSpawned++;
                    diagnostics.LogBoth("BOSS-ACTOR-VISUAL overhead id=" + id + " instance="
                        + (state.overhead == null ? 0 : state.overhead.GetInstanceID()));
                }
                if (state.overhead != null && updateOverhead)
                {
                    tk2dSpriteAnimator animator = state.overhead.GetComponent<tk2dSpriteAnimator>();
                    if (animator != null)
                    {
                        string clipName = state.overheadPhase == BossActorVisualWire.FaceOut
                            ? "rage_face_vfx_out" : "rage_face_vfx";
                        if (state.overheadPhase == BossActorVisualWire.FaceOut && !state.overheadOut)
                        {
                            animator.PlayAndDestroyObject(clipName, delegate
                            {
                                state.overhead = null;
                                state.overheadOut = false;
                            });
                            state.overheadOut = true;
                        }
                        tk2dSpriteAnimationClip clip = animator.GetClipByName(clipName);
                        animator.deferNextStartClip = true;
                        animator.Play(clip, 0f, clip.fps, true);
                        animator.clipTime = state.overheadClipTime * clip.fps;
                        animator.SetFrame(animator.CurrentFrame, false);
                    }
                    else UnityEngine.Object.Destroy(state.overhead);
                }
            }
            catch (Exception error)
            {
                DropObjects(state);
                diagnostics.LogBoth("BOSS-ACTOR-VISUAL apply failed id=" + id + " error=" + error.GetType().Name);
            }
        }

        internal static void DropObjects(ActorState state)
        {
            if (state == null) return;
            if (state.body != null)
                try { SpawnManager.Despawn(state.body); } catch (Exception) { UnityEngine.Object.Destroy(state.body); }
            if (state.overhead != null)
                try { UnityEngine.Object.Destroy(state.overhead); } catch (Exception) { }
            state.body = null;
            state.overhead = null;
            state.overheadPlayed = false;
            state.overheadOut = false;
            state.overheadPhase = BossActorVisualWire.FaceNone;
            state.active = false;
        }

        internal static void Drop(Dictionary<int, ActorState> states, int id, ref long dropped)
        {
            ActorState state;
            if (!states.TryGetValue(id, out state)) return;
            if (state.body != null || state.overhead != null) dropped++;
            DropObjects(state);
            states.Remove(id);
        }

        internal static void Clear(Dictionary<int, ActorState> states)
        {
            foreach (KeyValuePair<int, ActorState> pair in states)
                DropObjects(pair.Value);
            states.Clear();
        }
    }
}
