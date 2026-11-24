using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #79: the replica deliberately never runs BroController.EnrageCR. Its persistent
        // body/overhead VFX therefore need an explicit authority state; the 0x10 body clip and
        // 0x8B tint already cover the other enrage presentation. Only presentation is replayed:
        // no heal, attack probabilities, movement speed, damage or native enrage coroutine.
        private static readonly FieldInfo BroEnrageActiveField = AccessTools.Field(
            typeof(BroController), "m_isEnraged");
        private static readonly FieldInfo BroOverheadInstanceField = AccessTools.Field(
            typeof(BroController), "m_overheadVfxInstance");
        private static readonly FieldInfo BroOverheadTimerField = AccessTools.Field(
            typeof(BroController), "m_overheadVfxTimer");

        private sealed class BossActorVisualState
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
            // 这台实体上一次解析到的 `BroController`（没有就是 null）。宿主每帧要遍历全部
            // `enemyStates`，而其中绝大多数不是 Bro 一族；不缓存就等于每帧每具小怪都做一次
            // `GetComponent<BroController>()`。判据带 actor 引用，换实例会重新解析。
            public AIActor broActor;
            public BroController bro;
        }

        private readonly Dictionary<int, BossActorVisualState> bossActorVisuals =
            new Dictionary<int, BossActorVisualState>();
        private long bossActorVisualSent, bossActorVisualReceived;
        internal long bossActorVisualBodySpawned, bossActorVisualOverheadSpawned, bossActorVisualDropped;

        private void TickBossActorVisuals(float dt)
        {
            if (IsClient) { TickClientBossActorVisuals(); return; }
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                AIActor actor = pair.Value == null ? null : pair.Value.actor;
                if (actor == null) continue;
                BossActorVisualState state;
                if (!bossActorVisuals.TryGetValue(pair.Key, out state))
                {
                    state = new BossActorVisualState();
                    bossActorVisuals[pair.Key] = state;
                    state.nextSendAt = 0f;
                }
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
                if (bro == null) continue;
                bool active = false;
                GameObject overhead = null;
                float elapsed = 0f;
                try
                {
                    active = BroEnrageActiveField != null && (bool)BroEnrageActiveField.GetValue(bro);
                    overhead = BroOverheadInstanceField.GetValue(bro) as GameObject;
                    elapsed = (float)BroOverheadTimerField.GetValue(bro);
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
                if (!transition && Time.unscaledTime < state.nextSendAt) continue;
                if (transition || state.overheadElapsed != elapsed || state.overheadClipTime != clipTime)
                {
                    state.active = active;
                    state.overheadPhase = phase;
                    state.overheadElapsed = elapsed;
                    state.overheadClipTime = clipTime;
                    if (++state.sequence == 0) state.sequence++;
                }
                if (state.sequence == 0) continue;
                state.nextSendAt = Time.unscaledTime + (active ? 0.5f : 2f);
                byte[] packet = BossActorVisualWire.Build(BossActorVisualWire.BroEnrage,
                    active, (ushort)pair.Key, state.sequence, ProtocolRevision, phase, elapsed, clipTime);
                if (BroadcastWorldPacket(packet)) bossActorVisualSent++;
                if (active) LogBoth("BOSS-ACTOR-VISUAL tx id=" + pair.Key + " seq=" + state.sequence
                    + " sent=" + bossActorVisualSent);
            }
        }

        private void HandleBossActorVisual(byte[] data)
        {
            if (!IsClient || !BossActorVisualWire.Valid(data, ProtocolRevision)) return;
            int id = BossActorVisualWire.ReadId(data);
            if (IsEnemyTombstoned(id)) return;
            uint sequence = BossActorVisualWire.ReadSequence(data);
            BossActorVisualState state;
            if (!bossActorVisuals.TryGetValue(id, out state))
            {
                state = new BossActorVisualState();
                bossActorVisuals[id] = state;
            }
            if (state.sequence != 0 && (int)(sequence - state.sequence) <= 0) return;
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
            bossActorVisualReceived++;
            if (state.active) LogBoth("BOSS-ACTOR-VISUAL rx id=" + id + " seq=" + sequence
                + " received=" + bossActorVisualReceived);
            if (!state.active) DropBossActorVisualObjects(state);
        }

        private void TickClientBossActorVisuals()
        {
            List<int> stale = null;
            foreach (KeyValuePair<int, BossActorVisualState> pair in bossActorVisuals)
            {
                int id = pair.Key;
                BossActorVisualState state = pair.Value;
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
                EnemyState enemy;
                if (!state.active || !enemyStates.TryGetValue(id, out enemy)
                    || enemy == null || enemy.actor == null)
                {
                    if (!state.actorBound && state.active) continue;
                    if (state.body != null || state.overhead != null || state.active) DropBossActorVisualObjects(state);
                    // A remove can arrive before this tick. Do not keep a stale entry that could
                    // affect a later entity reusing the same id.
                    if (!enemyStates.ContainsKey(id))
                    {
                        if (stale == null) stale = new List<int>();
                        stale.Add(id);
                    }
                    continue;
                }
                AIActor actor = enemy.actor;
                state.actorBound = true;
                BroController bro = actor.GetComponent<BroController>();
                if (bro == null) continue;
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
                            bossActorVisualBodySpawned++;
                            LogBoth("BOSS-ACTOR-VISUAL body id=" + id + " instance=" + instance.GetInstanceID()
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
                        bossActorVisualOverheadSpawned++;
                        LogBoth("BOSS-ACTOR-VISUAL overhead id=" + id + " instance="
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
                    DropBossActorVisualObjects(state);
                    LogBoth("BOSS-ACTOR-VISUAL apply failed id=" + id + " error=" + error.GetType().Name);
                }
            }
            if (stale != null) for (int i = 0; i < stale.Count; i++) bossActorVisuals.Remove(stale[i]);
        }

        private static void DropBossActorVisualObjects(BossActorVisualState state)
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

        private void DropBossActorVisual(int id)
        {
            BossActorVisualState state;
            if (!bossActorVisuals.TryGetValue(id, out state)) return;
            if (state.body != null || state.overhead != null) bossActorVisualDropped++;
            DropBossActorVisualObjects(state);
            bossActorVisuals.Remove(id);
        }

        private void ClearBossActorVisuals()
        {
            foreach (KeyValuePair<int, BossActorVisualState> pair in bossActorVisuals)
                DropBossActorVisualObjects(pair.Value);
            bossActorVisuals.Clear();
        }
    }
}
