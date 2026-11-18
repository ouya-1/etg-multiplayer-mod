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

        private sealed class BossActorVisualState
        {
            public uint sequence;
            public bool active;
            public float nextSendAt;
            public GameObject body;
            public GameObject overhead;
            public float overheadElapsed;
            public bool overheadPlayed;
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
                BroController bro = actor.GetComponent<BroController>();
                if (bro == null) continue;
                bool active = false;
                try { active = BroEnrageActiveField != null && (bool)BroEnrageActiveField.GetValue(bro); }
                catch (Exception) { }
                BossActorVisualState state;
                if (!bossActorVisuals.TryGetValue(pair.Key, out state))
                {
                    state = new BossActorVisualState();
                    bossActorVisuals[pair.Key] = state;
                    state.nextSendAt = 0f;
                }
                if (state.active != active)
                {
                    state.active = active;
                    state.nextSendAt = 0f;
                    if (++state.sequence == 0) state.sequence++;
                }
                if (state.sequence == 0 || Time.unscaledTime < state.nextSendAt) continue;
                state.nextSendAt = Time.unscaledTime + (active ? 0.5f : 2f);
                byte[] packet = BossActorVisualWire.Build(BossActorVisualWire.BroEnrage,
                    active, (ushort)pair.Key, state.sequence, ProtocolRevision);
                if (BroadcastWorldPacket(packet)) bossActorVisualSent++;
                if (active) LogBoth("BOSS-ACTOR-VISUAL tx id=" + pair.Key + " seq=" + state.sequence
                    + " sent=" + bossActorVisualSent);
            }
        }

        private void HandleBossActorVisual(byte[] data)
        {
            if (!IsClient || !BossActorVisualWire.Valid(data, ProtocolRevision)) return;
            int id = BossActorVisualWire.ReadId(data);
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
                EnemyState enemy;
                if (!state.active || !enemyStates.TryGetValue(id, out enemy)
                    || enemy == null || enemy.actor == null)
                {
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
                    if (state.overhead == null && !state.overheadPlayed && bro.overheadVfx != null)
                    {
                        state.overhead = actor.PlayEffectOnActor(bro.overheadVfx,
                            new Vector3(0f, 1.375f, 0f), true, true);
                        state.overheadElapsed = 0f;
                        state.overheadPlayed = true;
                        bossActorVisualOverheadSpawned++;
                        LogBoth("BOSS-ACTOR-VISUAL overhead id=" + id + " instance="
                            + (state.overhead == null ? 0 : state.overhead.GetInstanceID()));
                    }
                    // Native BroController.Update retires the overhead face after 1.5 seconds.
                    // The body aura remains for the rest of the enraged survivor's life.
                    state.overheadElapsed += BraveTime.DeltaTime;
                    if (state.overhead != null && state.overheadElapsed > 1.5f)
                    {
                        tk2dSpriteAnimator animator = state.overhead.GetComponent<tk2dSpriteAnimator>();
                        if (animator != null) animator.PlayAndDestroyObject("rage_face_vfx_out");
                        else UnityEngine.Object.Destroy(state.overhead);
                        state.overhead = null;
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
