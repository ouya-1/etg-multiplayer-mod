using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #23 allocation hooks (default off; ETGM_ALLOC_HOOKS=1).
        //
        // The segment probe (ALLOC-ATTR) can only say "the client allocates more in postUpd/render";
        // it cannot name the class inside the segment.  These hooks wrap the two per-bullet engine
        // methods that run there and charge GC.GetTotalMemory to them directly.  Only the outermost
        // hook measures, so the whole Projectile.Update body (including whatever it calls) is charged
        // once instead of being double counted by nested hooks.
        //
        // Cost: two GC.GetTotalMemory calls per patched call.  The probe self-test measured ~12 ns per
        // call, so a 600-bullet frame costs well under a millisecond; Harmony dispatch is the larger
        // cost and is why this stays behind an environment switch.
        private static bool allocHooksEnabled;
        private static int allocHookDepth;
        private static long allocHookMark;
        private static int allocHookTag;
        private static long hookProjectileSum, hookAnimatorSum;
        private static long hookProjectileCalls, hookAnimatorCalls;
        private const int AllocHookNone = 0;
        private const int AllocHookProjectile = 1;
        private const int AllocHookAnimator = 2;

        private void InstallAllocHooks(Harmony harmony)
        {
            if (Environment.GetEnvironmentVariable("ETGM_ALLOC_HOOKS") != "1") return;
            allocHooksEnabled = true;
            int installed = 0;
            MethodInfo projectile = AccessTools.Method(typeof(Projectile), "Update", Type.EmptyTypes);
            if (projectile != null)
            {
                harmony.Patch(projectile,
                    prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("AllocHookProjectilePrefix")),
                    finalizer: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("AllocHookProjectileFinalizer")));
                installed++;
            }
            MethodInfo animator = AccessTools.Method(typeof(tk2dSpriteAnimator), "LateUpdate", Type.EmptyTypes);
            if (animator != null)
            {
                harmony.Patch(animator,
                    prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("AllocHookAnimatorPrefix")),
                    finalizer: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("AllocHookAnimatorFinalizer")));
                installed++;
            }
            LogBoth("ALLOC-HOOK installed=" + installed + " projectileUpdate=" + (projectile != null)
                + " animatorLateUpdate=" + (animator != null));
        }

        public static void AllocHookProjectilePrefix() { AllocHookEnter(AllocHookProjectile); }
        public static Exception AllocHookProjectileFinalizer(Exception __exception) { AllocHookExit(AllocHookProjectile); return __exception; }
        public static void AllocHookAnimatorPrefix() { AllocHookEnter(AllocHookAnimator); }
        public static Exception AllocHookAnimatorFinalizer(Exception __exception) { AllocHookExit(AllocHookAnimator); return __exception; }

        private static void AllocHookEnter(int tag)
        {
            if (!allocHooksEnabled) return;
            if (allocHookDepth == 0)
            {
                allocHookMark = GC.GetTotalMemory(false);
                allocHookTag = tag;
            }
            allocHookDepth++;
        }

        private static void AllocHookExit(int tag)
        {
            if (!allocHooksEnabled || allocHookDepth <= 0) return;
            allocHookDepth--;
            if (allocHookDepth != 0) return;
            long delta = GC.GetTotalMemory(false) - allocHookMark;
            if (allocHookTag == AllocHookProjectile)
            {
                hookProjectileCalls++;
                if (delta > 0) hookProjectileSum += delta;
            }
            else if (allocHookTag == AllocHookAnimator)
            {
                hookAnimatorCalls++;
                if (delta > 0) hookAnimatorSum += delta;
            }
            allocHookTag = AllocHookNone;
        }

        private string DescribeAllocHooks(double frames)
        {
            if (!allocHooksEnabled) return "";
            double f = frames <= 0 ? 1 : frames;
            string text = " hookProjKB/f=" + ((hookProjectileSum / 1024.0) / f)
                    .ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " hookProjCalls/f=" + (hookProjectileCalls / f)
                    .ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " hookAnimKB/f=" + ((hookAnimatorSum / 1024.0) / f)
                    .ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " hookAnimCalls/f=" + (hookAnimatorCalls / f)
                    .ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            hookProjectileSum = hookAnimatorSum = 0;
            hookProjectileCalls = hookAnimatorCalls = 0;
            return text;
        }
    }
}
