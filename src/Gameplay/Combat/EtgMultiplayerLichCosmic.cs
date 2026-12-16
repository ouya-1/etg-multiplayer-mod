using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class LichCosmicState
        {
            public uint sequence;
            public bool active;
            public float nextSendAt;
            public float pendingUntil;
            public uint appliedSequence;
            public string shader;
            public string texture;
            public byte keywords;
            public Material originalMaterial;
            public Shader originalShader;
            public bool ownsMaterial;
            public Material cosmicMaterial;
            public tk2dBaseSprite sprite;
            public AIActor actor;
            public bool originalUsesOverrideMaterial;
            public Material originalSharedMaterial;
            public Shader originalOverrideShader;
            public bool brightnessClampOff;
            public bool ownedActive;
        }

        private readonly Dictionary<int, LichCosmicState> lichCosmics =
            new Dictionary<int, LichCosmicState>();
        private readonly Dictionary<int, LichCosmicState> pendingLichCosmics =
            new Dictionary<int, LichCosmicState>();
        private readonly List<int> lichCosmicRetryKeys = new List<int>();
        private int lichCosmicRetryCursor;
        private const int LichCosmicPendingCapacity = 32, LichCosmicPendingPerTick = 4;
        private const float LichCosmicPendingLifetime = 15f;
        private long lichCosmicSent, lichCosmicReceived, lichCosmicApplied, lichCosmicRestored;

        private void TickLichCosmic(float deltaTime)
        {
            if (!sessionStarted)
            {
                ClearLichCosmic();
                return;
            }
            if (IsClient)
            {
                ApplyPendingLichCosmics();
                return;
            }
            if (!HasLiveBosses && lichCosmics.Count == 0) return;
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                AIActor actor = pair.Value == null ? null : pair.Value.actor;
                LichCosmicState state;
                lichCosmics.TryGetValue(pair.Key, out state);
                bool cosmic = false;
                Material material = null;
                Texture texture = null;
                if (actor != null && actor.sprite != null && actor.sprite.renderer != null)
                {
                    LichIntroDoer doer = actor.GetComponentInChildren<LichIntroDoer>(true);
                    if (doer != null) material = actor.sprite.renderer.sharedMaterial;
                    if (material != null
                        && material.shader != null
                        && material.shader.name == "Brave/PlayerShaderEevee")
                    {
                        texture = material.HasProperty("_EeveeTex")
                            ? material.GetTexture("_EeveeTex") : null;
                        cosmic = texture != null && !string.IsNullOrEmpty(texture.name);
                    }
                }
                if (cosmic)
                {
                    if (state == null)
                    {
                        state = new LichCosmicState();
                        lichCosmics[pair.Key] = state;
                    }
                    byte keywords = material.IsKeywordEnabled("BRIGHTNESS_CLAMP_OFF")
                        ? LichCosmicWire.BrightnessClampOff : (byte)0;
                    bool changed = !state.active || state.shader != material.shader.name
                        || state.texture != texture.name || state.keywords != keywords
                        || state.sequence == 0;
                    if (changed)
                    {
                        state.active = true;
                        state.shader = material.shader.name;
                        state.texture = texture.name;
                        state.keywords = keywords;
                        if (++state.sequence == 0) state.sequence++;
                        state.nextSendAt = 0f;
                    }
                }
                else
                {
                    if (state == null) continue;
                    if (state.active)
                    {
                        state.active = false;
                        state.shader = "";
                        state.texture = "";
                        state.keywords = 0;
                        if (++state.sequence == 0) state.sequence++;
                        state.nextSendAt = 0f;
                    }
                }
                if (state.sequence == 0 || Time.unscaledTime < state.nextSendAt) continue;
                state.nextSendAt = Time.unscaledTime + (state.active ? 0.5f : 2f);
                byte[] packet = LichCosmicWire.Build((ushort)pair.Key, state.sequence, state.active,
                    state.shader, state.texture, state.keywords, ProtocolRevision);
                if (BroadcastWorldPacket(packet)) lichCosmicSent++;
            }
        }

        private void HandleLichCosmic(byte[] data)
        {
            if (!IsClient || !LichCosmicWire.Valid(data, ProtocolRevision)) return;
            int id = LichCosmicWire.ReadId(data);
            uint sequence = LichCosmicWire.ReadSequence(data);
            LichCosmicState current;
            if (lichCosmics.TryGetValue(id, out current) && current.sequence != 0
                && (int)(sequence - current.sequence) <= 0)
            {
                if (sequence != current.sequence || current.appliedSequence == sequence
                    || pendingLichCosmics.ContainsKey(id) || pendingLichCosmics.Count >= LichCosmicPendingCapacity) return;
                current.pendingUntil = Time.unscaledTime + LichCosmicPendingLifetime;
                pendingLichCosmics[id] = current;
                TryApplyPendingLichCosmic(id, current);
                return;
            }
            if (pendingLichCosmics.Count >= LichCosmicPendingCapacity && !pendingLichCosmics.ContainsKey(id)) return;
            LichCosmicState state = current ?? new LichCosmicState();
            state.sequence = sequence;
            state.active = LichCosmicWire.IsActive(data);
            state.shader = LichCosmicWire.ReadShader(data);
            state.texture = LichCosmicWire.ReadTexture(data);
            state.keywords = LichCosmicWire.ReadKeywords(data);
            state.pendingUntil = Time.unscaledTime + LichCosmicPendingLifetime;
            lichCosmics[id] = state;
            pendingLichCosmics[id] = state;
            lichCosmicReceived++;
            TryApplyPendingLichCosmic(id, state);
        }

        private void ApplyPendingLichCosmics()
        {
            if (pendingLichCosmics.Count == 0) return;
            lichCosmicRetryKeys.Clear();
            lichCosmicRetryKeys.AddRange(pendingLichCosmics.Keys);
            int count = lichCosmicRetryKeys.Count;
            lichCosmicRetryCursor %= count;
            for (int index = 0; index < Math.Min(count, LichCosmicPendingPerTick); index++)
            {
                int id = lichCosmicRetryKeys[lichCosmicRetryCursor];
                if (++lichCosmicRetryCursor == count) lichCosmicRetryCursor = 0;
                LichCosmicState state;
                if (pendingLichCosmics.TryGetValue(id, out state)) TryApplyPendingLichCosmic(id, state);
            }
        }

        private void TryApplyPendingLichCosmic(int id, LichCosmicState state)
        {
            if (Time.unscaledTime >= state.pendingUntil)
            {
                pendingLichCosmics.Remove(id);
                if (state.appliedSequence == 0) lichCosmics.Remove(id);
            }
            else if (ApplyLichCosmic(id, state))
            {
                state.appliedSequence = state.sequence;
                pendingLichCosmics.Remove(id);
            }
        }

        private bool ApplyLichCosmic(int id, LichCosmicState state)
        {
            EnemyState enemy;
            if (state == null || !enemyStates.TryGetValue(id, out enemy)
                || enemy == null || enemy.actor == null) return false;
            AIActor actor = enemy.actor;
            tk2dBaseSprite sprite = actor.sprite;
            if (sprite == null || sprite.renderer == null) return false;
            if (!state.active)
            {
                RestoreActiveLichCosmic(state);
                return true;
            }
            Shader shader = ShaderCache.Acquire(state.shader);
            LichIntroDoer doer = actor.GetComponentInChildren<LichIntroDoer>(true);
            Texture texture = doer != null && doer.CosmicTex != null
                && doer.CosmicTex.name == state.texture ? doer.CosmicTex : null;
            if (shader == null || texture == null) return false;
            if (state.originalMaterial == null)
            {
                state.originalMaterial = sprite.renderer.sharedMaterial;
                if (state.originalMaterial == null) return false;
                state.originalShader = state.originalMaterial.shader;
                state.brightnessClampOff = state.originalMaterial.IsKeywordEnabled("BRIGHTNESS_CLAMP_OFF");
                state.sprite = sprite;
                state.actor = actor;
                state.originalUsesOverrideMaterial = sprite.usesOverrideMaterial;
                state.originalSharedMaterial = sprite.renderer.sharedMaterial;
                state.originalOverrideShader = actor.OverrideBlackPhantomShader;
            }
            if (!state.ownsMaterial)
            {
                state.cosmicMaterial = new Material(state.originalSharedMaterial);
                state.ownsMaterial = true;
            }
            Material material = state.cosmicMaterial;
            sprite.usesOverrideMaterial = true;
            sprite.renderer.sharedMaterial = material;
            sprite.renderer.material = material;
            material.shader = shader;
            material.SetTexture("_EeveeTex", texture);
            if ((state.keywords & LichCosmicWire.BrightnessClampOff) != 0)
            {
                material.DisableKeyword("BRIGHTNESS_CLAMP_ON");
                material.EnableKeyword("BRIGHTNESS_CLAMP_OFF");
            }
            else
            {
                material.DisableKeyword("BRIGHTNESS_CLAMP_OFF");
                material.EnableKeyword("BRIGHTNESS_CLAMP_ON");
            }
            actor.OverrideBlackPhantomShader = shader;
            state.ownedActive = true;
            lichCosmicApplied++;
            return true;
        }

        private void RestoreActiveLichCosmic(LichCosmicState state)
        {
            if (!state.ownedActive) return;
            RestoreLichCosmicState(state);
            state.ownedActive = false;
        }

        private void RestoreLichCosmicState(LichCosmicState state)
        {
            if (state == null) return;
            if (state.sprite != null && state.sprite.renderer != null)
            {
                tk2dBaseSprite sprite = state.sprite;
                sprite.usesOverrideMaterial = state.originalUsesOverrideMaterial;
                if (state.originalSharedMaterial != null)
                {
                    sprite.renderer.sharedMaterial = state.originalSharedMaterial;
                    sprite.renderer.material = state.originalSharedMaterial;
                }
                else if (state.originalMaterial != null && state.originalShader != null)
                {
                    state.originalMaterial.shader = state.originalShader;
                    sprite.renderer.material = state.originalMaterial;
                }
                if (state.originalSharedMaterial != null)
                {
                    if (state.brightnessClampOff)
                    {
                        state.originalSharedMaterial.EnableKeyword("BRIGHTNESS_CLAMP_OFF");
                        state.originalSharedMaterial.DisableKeyword("BRIGHTNESS_CLAMP_ON");
                    }
                    else
                    {
                        state.originalSharedMaterial.DisableKeyword("BRIGHTNESS_CLAMP_OFF");
                        state.originalSharedMaterial.EnableKeyword("BRIGHTNESS_CLAMP_ON");
                    }
                }
            }
            if (state.actor != null) state.actor.OverrideBlackPhantomShader = state.originalOverrideShader;
            if (state.cosmicMaterial != null) UnityEngine.Object.Destroy(state.cosmicMaterial);
            state.cosmicMaterial = null;
            state.ownsMaterial = false;
            state.ownedActive = false;
            lichCosmicRestored++;
        }

        private void RestoreLichCosmic(int id)
        {
            LichCosmicState state;
            if (lichCosmics.TryGetValue(id, out state)) RestoreLichCosmicState(state);
            lichCosmics.Remove(id);
            pendingLichCosmics.Remove(id);
        }

        private void ClearLichCosmic()
        {
            List<int> ids = new List<int>(lichCosmics.Keys);
            for (int i = 0; i < ids.Count; i++) RestoreLichCosmic(ids[i]);
            lichCosmics.Clear();
            pendingLichCosmics.Clear();
            lichCosmicRetryKeys.Clear();
            lichCosmicRetryCursor = 0;
        }
    }
}
