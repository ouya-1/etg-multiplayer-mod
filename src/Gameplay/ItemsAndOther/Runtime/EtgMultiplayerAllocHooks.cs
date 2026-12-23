using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : FrameAllocationAttribution.IHost
    {
        bool CacheCensusReporter.IHost.IsClient { get { return IsClient; } }
        bool FrameAllocationAttribution.IHost.VerboseLogs { get { return verboseLogs; } }
        bool FrameAllocationAttribution.IHost.PerfReportAlways { get { return perfReportAlways; } }
        bool FrameAllocationAttribution.IHost.HeavyRecorder { get { return AllocRecHeavy; } }
        long FrameAllocationAttribution.IHost.AudioHookTicks { get { return authoredAudioHookSample.Ticks; } }
        int FrameAllocationAttribution.IHost.AudioHookCalls { get { return authoredAudioHookSample.Calls; } }
        Camera FrameAllocationAttribution.IHost.LastRenderCamera { set { allocRenderCamera = value; } }
        string FrameAllocationAttribution.IHost.DescribeHooks(double frames) { return DescribeAllocHooks(frames); }
        void FrameAllocationAttribution.IHost.RecordFrameEnd(long prevD, long mod, long pre, long mid, long tail,
            float engineMs, int gcDelta, float now)
        {
            AllocRecorderFrameEnd(prevD, mod, pre, mid, tail, engineMs, gcDelta, now);
        }

        private readonly FrameAllocationAttribution allocAttributionState = new FrameAllocationAttribution();
        private static readonly float allocReportIntervalSeconds = FrameAllocationAttribution.ReadAllocReportInterval();

        // Recorder and the frame ledger read these views; the sampler keeps the only values.
        private bool allocCameraHooked { get { return allocAttributionState.CameraHooked; } }
        private long allocMarkA { get { return allocAttributionState.MarkA; } set { allocAttributionState.MarkA = value; } }
        private long allocMarkD { get { return allocAttributionState.MarkD; } }
        private long allocMarkLate { get { return allocAttributionState.MarkLate; } }
        private long allocMarkPreRender { get { return allocAttributionState.MarkPreRender; } }
        private long allocMarkPostRender { get { return allocAttributionState.MarkPostRender; } }
        private float allocTB { get { return allocAttributionState.TB; } }
        private float allocTC { get { return allocAttributionState.TC; } }
        private float allocTD { get { return allocAttributionState.TD; } }
        private float allocTLate { get { return allocAttributionState.TLate; } }
        private float allocTPre { get { return allocAttributionState.TPre; } }
        private float allocTPostFirst { get { return allocAttributionState.TPostFirst; } }
        private float allocTPostLast { get { return allocAttributionState.TPostLast; } }
        private long allocProbeNs { get { return allocAttributionState.ProbeNs; } }

        // #23 / 用户 2026-10-19 观察：可破坏物破碎 与 近距离多弹幕命中 会"突然卡一下"。
        // 两件事的共同点是**同帧大量 Wwise PostEvent**，而 `PostAuthoredAudio` 是每个 PostEvent
        // 都要走的 Harmony 钩子（还会沿 transform 父链找 NativeEnemyQuarantine）。
        // 下面把钩子耗时按帧累计，并在长帧里记录"该帧钩子占多少"。
        private sealed class AuthoredAudioHookSampleCore
        {
            private long aaHookTicks;
            private int aaHookCalls;

            internal long Ticks { get { return aaHookTicks; } }
            internal int Calls { get { return aaHookCalls; } }

            internal void BeginFrame()
            {
                aaHookTicks = 0;
                aaHookCalls = 0;
            }

            internal void RecordCall(long elapsedTicks)
            {
                aaHookTicks += elapsedTicks;
                aaHookCalls++;
            }
        }

        private readonly AuthoredAudioHookSampleCore authoredAudioHookSample = new AuthoredAudioHookSampleCore();

        private static long AllocNow() { return FrameAllocationAttribution.AllocNow(); }
        private void AllocSelfTest() { allocAttributionState.SelfTest(this); }
        private void AllocHookCamera() { allocAttributionState.HookCamera(this); }
        private void AllocMarkSession() { allocAttributionState.MarkSession(); }
        private void AllocMarkTail() { allocAttributionState.MarkTail(); }
        private void AllocLateProbe() { allocAttributionState.LateProbe(); }
        private void AllocFrameEnd() { allocAttributionState.EndFrame(allocReportIntervalSeconds); }

        private void AllocFrameBegin()
        {
            AllocSelfTest();
            AllocHookCamera();
            allocAttributionState.aaFrameStartRealtime = Time.realtimeSinceStartup;
            authoredAudioHookSample.BeginFrame();
            AllocRecorderFrameBegin(Time.realtimeSinceStartup);
            allocAttributionState.allocT0 = Time.realtimeSinceStartup;
            allocMarkA = AllocNow();
        }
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
