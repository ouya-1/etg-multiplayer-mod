using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PressureCollisionOrigin
        {
            public PixelCollider mover, target;
            public SpeculativeRigidbody body;
            public int frame;
            public uint generation;
        }

        private readonly Dictionary<CollisionData, PressureCollisionOrigin> pressureCollisionOrigins =
            new Dictionary<CollisionData, PressureCollisionOrigin>();
        private int pressureCollisionOriginFrame = -1;

        partial void InstallPressureCollisionOriginHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PhysicsEngine), "SingleCollision"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureOriginSinglePrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureOriginSinglePostfix"));
            harmony.Patch(typeof(CollisionData).GetMethod("SetAll", new[] { typeof(LinearCastResult) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureOriginSetPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureOriginSetPostfix"));
            harmony.Patch(typeof(CollisionData).GetMethod("SetAll", new[] { typeof(CollisionData) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureOriginCopyPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureOriginSetPostfix"));
            harmony.Patch(typeof(CollisionData).GetMethod("GetInverse"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureOriginInversePostfix"));
            harmony.Patch(typeof(CollisionData).GetMethod("Cleanup"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureOriginCleanupPrefix"));
        }

        private bool PressureOriginPair(PixelCollider mover, PixelCollider target)
        {
            if (!IsClient || !sessionStarted || mover == null || target == null || mover == target) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            if (player == null || player.specRigidbody == null) return false;
            bool moverIsPlayer = player.specRigidbody.PixelColliders.Contains(mover);
            PixelCollider platePixels = moverIsPlayer ? target : mover;
            if (!moverIsPlayer && !player.specRigidbody.PixelColliders.Contains(target)) return false;
            for (int i = 0; i < pressureDoorBindings.Count; i++)
            {
                PressurePlate plate = pressureDoorBindings[i].plate;
                if (plate != null && plate.specRigidbody != null
                    && plate.specRigidbody.PixelColliders.Contains(platePixels)
                    && PressureDoorBindingInWorld(pressureDoorBindings[i])) return true;
            }
            return false;
        }

        private PressureCollisionOrigin FindPressureOrigin(CollisionData collision)
        {
            PressureCollisionOrigin origin;
            if (collision == null || !pressureCollisionOrigins.TryGetValue(collision, out origin)
                || origin.frame != Time.frameCount || origin.generation != pressureContactGeneration
                || !((collision.MyPixelCollider == origin.mover && collision.OtherPixelCollider == origin.target)
                    || (collision.MyPixelCollider == origin.target && collision.OtherPixelCollider == origin.mover)))
                return null;
            return origin;
        }

        private void StorePressureOrigin(CollisionData collision, PressureCollisionOrigin origin)
        {
            if (pressureCollisionOriginFrame != Time.frameCount)
            {
                pressureCollisionOrigins.Clear();
                pressureCollisionOriginFrame = Time.frameCount;
            }
            if (collision == null) return;
            pressureCollisionOrigins.Remove(collision);
            if (origin == null || origin.frame != Time.frameCount
                || origin.generation != pressureContactGeneration
                || pressureCollisionOrigins.Count >= PressureDoorTerminalCapacity) return;
            if ((collision.MyPixelCollider == origin.mover && collision.OtherPixelCollider == origin.target)
                || (collision.MyPixelCollider == origin.target && collision.OtherPixelCollider == origin.mover))
                pressureCollisionOrigins.Add(collision, origin);
        }

        public static void PressureOriginSetPrefix(CollisionData __instance, LinearCastResult __0,
            out object __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                plugin.pressureCollisionOrigins.Remove(__instance);
                // A result can be synthesized for overlap or modified by a
                // pre-collision subscriber. Only the enclosing caller supplies origin.
            }
            catch (Exception e) { plugin.ReportPressureContactFailure("pressure-origin", e.Message); }
        }

        public static void PressureOriginSinglePrefix(SpeculativeRigidbody __0, PixelCollider __1,
            PixelCollider __3, out object __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                if (__0 != null && __0.PixelColliders.Contains(__1) && plugin.PressureOriginPair(__1, __3))
                    __state = new PressureCollisionOrigin { body = __0, mover = __1, target = __3,
                        frame = Time.frameCount, generation = plugin.pressureContactGeneration };
            }
            catch (Exception e) { plugin.ReportPressureContactFailure("pressure-origin", e.Message); }
        }

        public static void PressureOriginSinglePostfix(CollisionData __result, object __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                PressureCollisionOrigin origin = __state as PressureCollisionOrigin;
                if (__result == null || origin == null || __result.MyRigidbody != origin.body
                    || __result.MyPixelCollider != origin.mover || __result.OtherPixelCollider != origin.target)
                    origin = null;
                plugin.StorePressureOrigin(__result, origin);
            }
            catch (Exception e) { plugin.ReportPressureContactFailure("pressure-origin", e.Message); }
        }

        public static void PressureOriginCopyPrefix(CollisionData __instance, CollisionData __0,
            out object __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try
            {
                // Capture first: SetAll(this) must retain its source identity.
                __state = plugin.FindPressureOrigin(__0);
                plugin.pressureCollisionOrigins.Remove(__instance);
            }
            catch (Exception e) { plugin.ReportPressureContactFailure("pressure-origin", e.Message); }
        }

        public static void PressureOriginSetPostfix(CollisionData __instance, object __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try { plugin.StorePressureOrigin(__instance, __state as PressureCollisionOrigin); }
            catch (Exception e) { plugin.ReportPressureContactFailure("pressure-origin", e.Message); }
        }

        public static void PressureOriginInversePostfix(CollisionData __instance, CollisionData __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try { plugin.StorePressureOrigin(__result, plugin.FindPressureOrigin(__instance)); }
            catch (Exception e) { plugin.ReportPressureContactFailure("pressure-origin", e.Message); }
        }

        public static void PressureOriginCleanupPrefix(CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null) return;
            try { plugin.pressureCollisionOrigins.Remove(__0); }
            catch (Exception e) { plugin.ReportPressureContactFailure("pressure-origin", e.Message); }
        }

        partial void ResolvePressureCollisionOrigin(PressureContact contact, CollisionData collision,
            PixelCollider playerPixels)
        {
            PressureCollisionOrigin origin = FindPressureOrigin(collision);
            contact.moverKnown = origin != null;
            contact.playerIsMover = origin != null && origin.mover == playerPixels;
        }

        partial void ClearPressureCollisionOrigins()
        {
            pressureCollisionOrigins.Clear();
            pressureCollisionOriginFrame = -1;
        }
    }
}
