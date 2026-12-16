using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;

namespace EtgMultiplayer
{
    internal static class ProjectileReflectionAgunimNative
    {
        internal static bool IsReflectable(Projectile projectile)
        {
            return projectile != null && projectile.GetComponent<AgunimReflectProjectile>() != null;
        }

        private static readonly FieldInfo PlayerReflectsField =
            AccessTools.Field(typeof(AgunimReflectProjectile), "m_playerReflects");

        // Unity can recycle instance IDs. A hit must belong to this exact component,
        // without keeping retired components alive for the lifetime of the cache.
        private struct ConfigHashEntry
        {
            internal WeakReference Component;
            internal uint Hash;
        }

        private static readonly Dictionary<int, ConfigHashEntry> CachedConfigHashes =
            new Dictionary<int, ConfigHashEntry>(16);

        internal static bool SuppressPredictedFeedback;
        internal static bool SuppressPredictedAudio;
        internal static bool SuppressPredictedFriction;
        internal static bool SuppressPredictedVfx;

        internal static float GetExpectedPlayerReflectFriction(Projectile projectile)
        {
            if (projectile == null || PlayerReflectsField == null) return 0.065f;
            AgunimReflectProjectile comp = projectile.GetComponent<AgunimReflectProjectile>();
            if (comp == null || comp.PlayerReflectFriction == null || comp.PlayerReflectFriction.Length == 0)
                return 0.065f;
            int idx = (int)PlayerReflectsField.GetValue(comp);
            if (idx < 0) idx = 0;
            if (idx >= comp.PlayerReflectFriction.Length) idx = comp.PlayerReflectFriction.Length - 1;
            float val = comp.PlayerReflectFriction[idx];
            if (float.IsNaN(val) || float.IsInfinity(val) || val <= 0f) return 0.065f;
            return val;
        }

        internal static void ClearConfigCache()
        {
            CachedConfigHashes.Clear();
        }

        private static void HashInt32(ref uint h, int value)
        {
            uint u = unchecked((uint)value);
            h = (h ^ (u & 0xFFu)) * 16777619u;
            h = (h ^ ((u >> 8) & 0xFFu)) * 16777619u;
            h = (h ^ ((u >> 16) & 0xFFu)) * 16777619u;
            h = (h ^ ((u >> 24) & 0xFFu)) * 16777619u;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatIntUnion
        {
            [FieldOffset(0)] public float f;
            [FieldOffset(0)] public int i;
        }

        private static void HashSingle(ref uint h, float value)
        {
            FloatIntUnion u = new FloatIntUnion();
            u.f = value;
            HashInt32(ref h, u.i);
        }

        private static bool HashFloatArray(ref uint h, float[] values)
        {
            if (values == null) return false;
            HashInt32(ref h, values.Length);
            for (int i = 0; i < values.Length; i++)
            {
                float v = values[i];
                if (float.IsNaN(v) || float.IsInfinity(v)) return false;
                HashSingle(ref h, v);
            }
            return true;
        }

        private static bool TryComponent(Projectile projectile, out AgunimReflectProjectile component)
        {
            component = null;
            if (projectile == null || !projectile.gameObject.activeInHierarchy) return false;
            AgunimReflectProjectile[] components = projectile.GetComponents<AgunimReflectProjectile>();
            if (components.Length == 0) return true;
            if (components.Length != 1 || components[0] == null
                || components[0].GetType() != typeof(AgunimReflectProjectile)
                || projectile.spriteAnimator == null || PlayerReflectsField == null
                || PlayerReflectsField.FieldType != typeof(int) || PlayerReflectsField.IsStatic) return false;
            component = components[0];
            return true;
        }

        // Numeric tuning identity only; this fingerprint is not authentication or VFX identity.
        private static bool TryConfiguration(AgunimReflectProjectile component, out uint hash)
        {
            hash = 0u;
            int instanceId = component.GetInstanceID();
            ConfigHashEntry cached;
            if (CachedConfigHashes.TryGetValue(instanceId, out cached)
                && ReferenceEquals(cached.Component.Target, component))
            {
                hash = cached.Hash;
                return true;
            }
            if (component.NumBounces == null) return false;
            uint h = 2166136261u;
            HashInt32(ref h, component.NumBounces.Length);
            for (int i = 0; i < component.NumBounces.Length; i++) HashInt32(ref h, component.NumBounces[i]);
            if (!HashFloatArray(ref h, component.SpeedIncreases)) return false;
            if (!HashFloatArray(ref h, component.AnimSpeedMultipliers)) return false;
            if (!HashFloatArray(ref h, component.BossReflectSpreads)) return false;
            if (!HashFloatArray(ref h, component.PlayerReflectFriction)) return false;
            if (!HashFloatArray(ref h, component.BossReflectFriction)) return false;
            hash = h == 0u ? 1u : h;
            if (CachedConfigHashes.Count >= 64) CachedConfigHashes.Clear();
            CachedConfigHashes[instanceId] = new ConfigHashEntry {
                Component = new WeakReference(component), Hash = hash
            };
            return true;
        }

        private static bool CounterFits(AgunimReflectProjectile component, int count)
        {
            // A completed player reflection has already advanced these three array indices.
            // Boss arrays can be shorter when the last return hits instead of reflecting.
            return count >= 0 && count <= component.SpeedIncreases.Length
                && count <= component.AnimSpeedMultipliers.Length
                && count <= component.PlayerReflectFriction.Length;
        }

        internal static bool CanExecuteNextPlayerReflection(Projectile projectile)
        {
            AgunimReflectProjectile component;
            if (!TryComponent(projectile, out component)) return false;
            if (component == null) return true;
            int count = (int)PlayerReflectsField.GetValue(component);
            return count >= 0 && count < component.SpeedIncreases.Length
                && count < component.AnimSpeedMultipliers.Length
                && count < component.PlayerReflectFriction.Length;
        }

        internal static bool TryCapture(Projectile projectile, out ProjectileReflectionAgunimState state)
        {
            state = null;
            try
            {
                AgunimReflectProjectile component;
                if (!TryComponent(projectile, out component)) return false;
                if (component == null) return true;
                uint configuration;
                if (!TryConfiguration(component, out configuration)) return false;
                ProjectileReflectionAgunimState candidate = new ProjectileReflectionAgunimState(
                    (int)PlayerReflectsField.GetValue(component),
                    projectile.spriteAnimator.OverrideTimeScale, configuration);
                if (!candidate.IsValid || !CounterFits(component, candidate.PlayerReflects)) return false;
                state = candidate;
                return true;
            }
            catch { return false; }
        }

        // The caller must authenticate the lease and stop the object. Scalar restoration
        // on a replica grants no simulation rights; native execution still needs a grant.
        internal static bool TryRestoreStopped(Projectile projectile, ProjectileReflectionAgunimState state)
        {
            try
            {
                if (projectile == null || projectile.enabled || projectile.specRigidbody == null
                    || projectile.specRigidbody.enabled) return false;
                AgunimReflectProjectile component;
                if (!TryComponent(projectile, out component)) return false;
                if (component == null) return state == null;
                uint configuration;
                if (state == null || !state.IsValid || !TryConfiguration(component, out configuration)
                    || state.ConfigurationHash != configuration
                    || !CounterFits(component, state.PlayerReflects)) return false;
                tk2dSpriteAnimator animator = projectile.spriteAnimator;
                if (animator == null) return false;
                PlayerReflectsField.SetValue(component, state.PlayerReflects);
                animator.OverrideTimeScale = state.AnimationTimeScale;
                return true;
            }
            catch { return false; }
        }
    }
}
