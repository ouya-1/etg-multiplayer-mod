using System;
using System.IO;
using System.Reflection;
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
            if (component.NumBounces == null) return false;
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(component.NumBounces.Length);
                foreach (int value in component.NumBounces) writer.Write(value);
                foreach (float[] values in new float[][] { component.SpeedIncreases,
                    component.AnimSpeedMultipliers, component.BossReflectSpreads,
                    component.PlayerReflectFriction, component.BossReflectFriction })
                {
                    if (values == null) return false;
                    writer.Write(values.Length);
                    foreach (float value in values)
                    {
                        if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                        writer.Write(value);
                    }
                }
                hash = ProjectileReflectionObservationCodec.Hash(stream.ToArray());
                return true;
            }
        }

        private static bool CounterFits(AgunimReflectProjectile component, int count)
        {
            // A completed player reflection has already advanced these three array indices.
            // Boss arrays can be shorter when the last return hits instead of reflecting.
            return count >= 0 && count <= component.SpeedIncreases.Length
                && count <= component.AnimSpeedMultipliers.Length
                && count <= component.PlayerReflectFriction.Length;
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
