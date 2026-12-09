using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #23 扩展记录仪：给游戏/模组程序集里的 MonoBehaviour 无参 Update、LateUpdate 打计时补丁，
    // 并用预分配数组在热路径上累加（不 new、不打日志、不加字典）。再给每台相机追加
    // onPreCull/onPreRender/onPostRender，用来把 preRender 指到具体相机。
    public partial class EtgMultiplayerPlugin
    {
        private static readonly List<MethodBase> allocTimedMethods = new List<MethodBase>();
        private static Dictionary<MethodBase, int> allocTimedIndex;
        private static long[] allocMethodTicks = new long[0];
        private static long[] allocMethodCalls = new long[0];
        private static string[] allocMethodNames = new string[0];
        private static int[] allocMethodStackIdx = new int[128];
        private static long[] allocMethodStackTick = new long[128];
        private static int allocMethodDepth;
        private int allocMethodOverflow;

        private bool allocMethodTimersInstalled;
        internal int allocMethodsUpdate, allocMethodsLate, allocMethodPatchFailed, allocMethodSkipped;

        private struct CameraTiming
        {
            public int id; public string name;
            public float cullT, preT, postT;
            // 本条目最后一次收到回调的帧号：摘要只接受与待结算帧同号的条目，
            // 上一帧出现、本帧缺席的相机不会把旧时间带进这一帧。
            public int frameId;
        }
        private readonly List<CameraTiming> allocCameras = new List<CameraTiming>();
        // 相机条目按帧打戳：回调时写入 allocCameraFrameId；结算上一帧时用 allocCameraSummaryFrameId
        // 在摘要里筛条目，因此上一帧出现、本帧缺席的相机不会把旧时间带进来。
        private int allocCameraFrameId = 1;
        private int allocCameraSummaryFrameId;

        internal void InstallAllocMethodTimers()
        {
            if (allocMethodTimersInstalled) return;
            allocMethodTimersInstalled = true;
            Harmony harmony = new Harmony("etgm.method.timers");
            TryPatchNamed(harmony, typeof(tk2dSprite), "Build", "tk2dSprite.Build");
            TryPatchNamed(harmony, typeof(tk2dSprite), "Update", "tk2dSprite.Update");
            TryPatchNamed(harmony, typeof(tk2dBaseSprite), "Build", "tk2dBaseSprite.Build");
            TryPatchNamed(harmony, typeof(tk2dBaseSprite), "Update", "tk2dBaseSprite.Update");
            var types = new List<Type>();
            var firstErrors = new List<string>();
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = null;
                try { name = asm.GetName() == null ? null : asm.GetName().Name; } catch (Exception) { name = null; }
                if (string.IsNullOrEmpty(name)) { allocMethodSkipped++; continue; }
                if (name.StartsWith("UnityEngine") || name.StartsWith("System") || name.StartsWith("mscorlib")
                    || name.StartsWith("Mono") || name.StartsWith("Harmony") || name.StartsWith("BepInEx")
                    || name.StartsWith("0Harmony") || name.StartsWith("UniTask") || name.StartsWith("netstandard"))
                { allocMethodSkipped++; continue; }
                LogBoth("PATCH-STAGE stage=asm-begin name=" + name);
                try { types.AddRange(asm.GetTypes()); }
                catch (ReflectionTypeLoadException ex)
                {
                    allocMethodSkipped++;
                    if (firstErrors.Count < 3) firstErrors.Add(name + ":" + ex.GetType().Name + ":" + ex.Message);
                    if (ex.Types != null) foreach (Type t in ex.Types) if (t != null) types.Add(t);
                }
                catch (Exception ex)
                {
                    allocMethodSkipped++;
                    if (firstErrors.Count < 3) firstErrors.Add(name + ":" + ex.GetType().Name + ":" + ex.Message);
                }
            }
            foreach (Type type in types)
            {
                if (type == null) { allocMethodPatchFailed++; continue; }
                if (type.ContainsGenericParameters) { allocMethodPatchFailed++; continue; }
                if (!typeof(MonoBehaviour).IsAssignableFrom(type)) continue;
                TryPatchTimer(harmony, type, "Update");
                TryPatchTimer(harmony, type, "LateUpdate");
            }
            // 槽 0 保留为空位，下标 0 表示“未登记”，所以哨兵必须插在头部；
            // 若追加到尾部，最后一枚真实方法会占用 0 号槽以外的位置，而尾部这个 null
            // 会作为 Dictionary 的 key 抛 ArgumentNullException(key)（上一轮 PATCH-FAIL）。
            allocTimedMethods.Insert(0, null);
            allocMethodTicks = new long[allocTimedMethods.Count + 8];
            allocMethodCalls = new long[allocTimedMethods.Count + 8];
            allocMethodNames = new string[allocTimedMethods.Count + 8];
            allocTimedIndex = new Dictionary<MethodBase, int>(allocTimedMethods.Count + 8);
            for (int i = 1; i < allocTimedMethods.Count; i++)
            {
                allocTimedIndex[allocTimedMethods[i]] = i;
                allocMethodNames[i] = allocTimedMethods[i].DeclaringType.Name + "." + allocTimedMethods[i].Name;
            }
            LogBoth("METHOD-PATCHES update=" + allocMethodsUpdate + " late=" + allocMethodsLate + " failed=" + allocMethodPatchFailed);
        }

        private void TryPatchTimer(Harmony harmony, Type type, string name)
        {
            MethodInfo method;
            try { method = AccessTools.DeclaredMethod(type, name, Type.EmptyTypes); }
            catch (Exception) { allocMethodPatchFailed++; return; }
            if (method == null) { allocMethodPatchFailed++; return; }
            if (method.ReturnType != typeof(void)) { allocMethodPatchFailed++; return; }
            if (method.ContainsGenericParameters) { allocMethodPatchFailed++; return; }
            try
            {
                harmony.Patch(method,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("AllocMethodPrefix",
                        BindingFlags.Static | BindingFlags.NonPublic)),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("AllocMethodFinalizer",
                        BindingFlags.Static | BindingFlags.NonPublic)));
                allocTimedMethods.Add(method);
                if (name == "Update") allocMethodsUpdate++; else allocMethodsLate++;
            }
            catch (Exception) { allocMethodPatchFailed++; }
        }

        private void TryPatchNamed(Harmony harmony, Type type, string name, string label)
        {
            MethodInfo method = null;
            try { method = AccessTools.DeclaredMethod(type, name, Type.EmptyTypes); } catch (Exception) { }
            if (method == null) { LogBoth("ALLOC-STOPWATCH " + label + "=skipped"); return; }
            try
            {
                harmony.Patch(method,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("AllocMethodPrefix",
                        BindingFlags.Static | BindingFlags.NonPublic)),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("AllocMethodFinalizer",
                        BindingFlags.Static | BindingFlags.NonPublic)));
                allocTimedMethods.Add(method);
                LogBoth("ALLOC-STOPWATCH " + label + "=ok");
            }
            catch (Exception) { allocMethodPatchFailed++; LogBoth("ALLOC-STOPWATCH " + label + "=failed"); }
        }

        // 热路径：只取时间戳、压/弹预分配栈，不加锁、不 new、不打日志。
        private static void AllocMethodPrefix(MethodBase __originalMethod)
        {
            int index;
            if (allocTimedIndex == null) return;
            if (!allocTimedIndex.TryGetValue(__originalMethod, out index)) return;
            int depth = allocMethodDepth;
            if (depth >= allocMethodStackIdx.Length) { Instance.allocMethodOverflow++; return; }
            allocMethodStackIdx[depth] = index;
            allocMethodStackTick[depth] = Stopwatch.GetTimestamp();
            allocMethodDepth = depth + 1;
        }

        private static Exception AllocMethodFinalizer(Exception __exception)
        {
            int depth = allocMethodDepth;
            if (depth <= 0) return __exception;
            depth--;
            allocMethodDepth = depth;
            int index = allocMethodStackIdx[depth];
            if (index <= 0 || index >= allocMethodTicks.Length) return __exception;
            allocMethodTicks[index] += Stopwatch.GetTimestamp() - allocMethodStackTick[depth];
            allocMethodCalls[index]++;
            return __exception;
        }

        internal void AllocCameraTripleHook()
        {
            Camera.onPreCull += AllocCamPreCull;
            Camera.onPreRender += AllocCamPreRender;
            Camera.onPostRender += AllocCamPostRender;
        }

        private void AllocCamPreCull(Camera camera) { TouchCamera(camera, Time.realtimeSinceStartup, 0); }
        private void AllocCamPreRender(Camera camera) { TouchCamera(camera, Time.realtimeSinceStartup, 1); }
        private void AllocCamPostRender(Camera camera) { TouchCamera(camera, Time.realtimeSinceStartup, 2); }

        private void TouchCamera(Camera camera, float t, int phase)
        {
            if (camera == null) return;
            int id = camera.GetInstanceID();
            for (int i = 0; i < allocCameras.Count; i++)
            {
                if (allocCameras[i].id != id) continue;
                CameraTiming e = allocCameras[i];
                // 进入新帧时先清空另外两个端点，避免上一帧的时间被当成本帧有效值。
                AllocRecorderPlan.CameraTouch(ref e.frameId, ref e.cullT, ref e.preT, ref e.postT,
                    allocCameraFrameId, phase, t);
                allocCameras[i] = e;
                return;
            }
            CameraTiming fresh = new CameraTiming { id = id, name = camera.name, cullT = 0f, preT = 0f, postT = 0f };
            AllocRecorderPlan.CameraTouch(ref fresh.frameId, ref fresh.cullT, ref fresh.preT, ref fresh.postT,
                allocCameraFrameId, phase, t);
            allocCameras.Add(fresh);
        }

        // 只摘要“本帧真的收到回调”的相机；端点缺失写 n/a，不跨帧拼接。
        internal string AllocCameraSummary()
        {
            if (allocCameras.Count == 0) return "cam none";
            System.Text.StringBuilder sb = new System.Text.StringBuilder(200);
            int shown = 0;
            for (int i = 0; i < allocCameras.Count; i++)
            {
                CameraTiming e = allocCameras[i];
                bool cullOk, preOk, postOk;
                AllocRecorderPlan.CameraEndpoints(e.frameId, allocCameraSummaryFrameId,
                    e.cullT, e.preT, e.postT, out cullOk, out preOk, out postOk);
                if (!cullOk && !preOk && !postOk) continue;
                float start = cullOk ? e.cullT : e.preT;
                float render = postOk && start > 0f ? (e.postT - start) * 1000f : -1f;
                sb.Append(" cam ").Append(e.name)
                  .Append(" cullMs=").Append(cullOk && preOk ? ((e.preT - e.cullT) * 1000f).ToString("0.0") : "n/a")
                  .Append(" renderMs=").Append(render < 0f ? "n/a" : render.ToString("0.0"))
                  .Append(" postMs=").Append(postOk ? "0.0" : "n/a");
                shown++;
            }
            if (shown == 0) return "cam none";
            return sb.ToString();
        }

        internal void AllocResetMethodCounters()
        {
            if (allocMethodTicks == null) return;
            Array.Clear(allocMethodTicks, 0, allocMethodTicks.Length);
            Array.Clear(allocMethodCalls, 0, allocMethodCalls.Length);
            allocMethodDepth = 0;
        }

        internal double AllocManagedMs()
        {
            if (allocMethodTicks == null) return 0.0;
            long sum = 0;
            for (int i = 0; i < allocMethodTicks.Length; i++) sum += allocMethodTicks[i];
            return sum * 1000.0 / Stopwatch.Frequency;
        }

        internal string AllocTopMethods(int max)
        {
            if (allocMethodTicks == null) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder(300);
            bool[] used = new bool[allocMethodTicks.Length];
            for (int n = 0; n < max; n++)
            {
                int best = -1;
                for (int i = 1; i < allocMethodTicks.Length; i++)
                {
                    if (used[i] || allocMethodCalls[i] == 0) continue;
                    if (best < 0 || allocMethodTicks[i] > allocMethodTicks[best]) best = i;
                }
                if (best < 0) break;
                used[best] = true;
                sb.Append(" top ").Append(allocMethodNames[best])
                  .Append(" ms=").Append((allocMethodTicks[best] * 1000.0 / Stopwatch.Frequency).ToString("0.0"))
                  .Append(" calls=").Append(allocMethodCalls[best]);
            }
            return sb.ToString();
        }
    }
}
