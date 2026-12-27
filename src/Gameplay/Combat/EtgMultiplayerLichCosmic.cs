using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class LichCosmicMaterialReplay
    {
        internal sealed class Entry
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
            public bool brightnessClampOn;
            public bool brightnessClampOff;
        }

        private const int PendingCapacity = 32, PendingPerTick = 4;
        private const float PendingLifetime = 15f;

        // Return only samples due for publication; refreshes keep the last sequence.
        internal static Entry Sample(Dictionary<int, Entry> entries, int id, AIActor actor)
        {
            Entry state;
            entries.TryGetValue(id, out state);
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
                    state = new Entry();
                    entries[id] = state;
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
                if (state == null) return null;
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
            if (state.sequence == 0 || Time.unscaledTime < state.nextSendAt) return null;
            state.nextSendAt = Time.unscaledTime + (state.active ? 0.5f : 2f);
            return state;
        }

        internal static Entry Receive(Dictionary<int, Entry> entries, Dictionary<int, Entry> pending,
            int id, byte[] data, ref long received)
        {
            uint sequence = LichCosmicWire.ReadSequence(data);
            Entry current;
            // A host refresh can arrive before this frame's retry sweep.
            if (pending.TryGetValue(id, out current) && current.sequence == sequence
                && !Expire(entries, pending, id, current)) return null;
            if (entries.TryGetValue(id, out current) && current.sequence != 0
                && (int)(sequence - current.sequence) <= 0)
            {
                if (sequence != current.sequence || current.appliedSequence == sequence
                    || pending.Count >= PendingCapacity) return null;
                current.pendingUntil = Time.unscaledTime + PendingLifetime;
                pending[id] = current;
                return current;
            }
            if (pending.Count >= PendingCapacity && !pending.ContainsKey(id)) return null;
            Entry state = current ?? new Entry();
            state.sequence = sequence;
            state.active = LichCosmicWire.IsActive(data);
            state.shader = LichCosmicWire.ReadShader(data);
            state.texture = LichCosmicWire.ReadTexture(data);
            state.keywords = LichCosmicWire.ReadKeywords(data);
            state.pendingUntil = Time.unscaledTime + PendingLifetime;
            entries[id] = state;
            pending[id] = state;
            received++;
            return state;
        }

        internal static int BeginRetries(Dictionary<int, Entry> pending, List<int> keys, ref int cursor)
        {
            if (pending.Count == 0) return 0;
            keys.Clear();
            keys.AddRange(pending.Keys);
            cursor %= keys.Count;
            return Math.Min(keys.Count, PendingPerTick);
        }

        internal static int NextRetry(List<int> keys, int keyCount, ref int cursor)
        {
            int id = keys[cursor];
            if (++cursor == keyCount) cursor = 0;
            return id;
        }

        internal static bool Expire(Dictionary<int, Entry> entries, Dictionary<int, Entry> pending,
            int id, Entry state)
        {
            if (Time.unscaledTime >= state.pendingUntil)
            {
                pending.Remove(id);
                if (state.appliedSequence == 0) entries.Remove(id);
                return true;
            }
            return false;
        }

        internal static bool Apply(AIActor actor, Entry state, ref long applied, ref long restored)
        {
            if (state == null || actor == null) return false;
            tk2dBaseSprite sprite = actor.sprite;
            if (sprite == null || sprite.renderer == null) return false;
            if (!state.active)
            {
                Restore(state, ref restored);
                return true;
            }
            Shader shader = ShaderCache.Acquire(state.shader);
            LichIntroDoer doer = actor.GetComponentInChildren<LichIntroDoer>(true);
            Texture texture = doer != null && doer.CosmicTex != null
                && doer.CosmicTex.name == state.texture ? doer.CosmicTex : null;
            if (shader == null || texture == null) return false;
            // The game can replace the material between cosmic effects.
            if (!state.ownsMaterial)
            {
                state.originalMaterial = sprite.renderer.sharedMaterial;
                if (state.originalMaterial == null) return false;
                state.originalShader = state.originalMaterial.shader;
                state.brightnessClampOn = state.originalMaterial.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON");
                state.brightnessClampOff = state.originalMaterial.IsKeywordEnabled("BRIGHTNESS_CLAMP_OFF");
                state.sprite = sprite;
                state.actor = actor;
                state.originalUsesOverrideMaterial = sprite.usesOverrideMaterial;
                state.originalSharedMaterial = sprite.renderer.sharedMaterial;
                state.originalOverrideShader = actor.OverrideBlackPhantomShader;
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
            applied++;
            return true;
        }

        internal static void Restore(Entry state, ref long restored)
        {
            if (state == null || !state.ownsMaterial) return;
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
                    if (state.brightnessClampOn) state.originalSharedMaterial.EnableKeyword("BRIGHTNESS_CLAMP_ON");
                    else state.originalSharedMaterial.DisableKeyword("BRIGHTNESS_CLAMP_ON");
                    if (state.brightnessClampOff) state.originalSharedMaterial.EnableKeyword("BRIGHTNESS_CLAMP_OFF");
                    else state.originalSharedMaterial.DisableKeyword("BRIGHTNESS_CLAMP_OFF");
                }
            }
            if (state.actor != null) state.actor.OverrideBlackPhantomShader = state.originalOverrideShader;
            if (state.cosmicMaterial != null) UnityEngine.Object.Destroy(state.cosmicMaterial);
            state.cosmicMaterial = null;
            state.ownsMaterial = false;
            restored++;
        }
    }
}
