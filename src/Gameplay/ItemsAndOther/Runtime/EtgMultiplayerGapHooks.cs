using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class EtgMultiplayerGapHooks
    {
        // ---------- 1) 回调间隙环（预分配 8 槽，热路径只写时间戳和 id） ----------
        private const int GapSlots = 8;
        private static long[] gapMs = new long[GapSlots];
        private static int[] gapFrom = new int[GapSlots];
        private static int[] gapTo = new int[GapSlots];
        private static int[] gapCam = new int[GapSlots];
        private static long gapLastTick;
        private static int gapLastId = -1, gapLastCam = -1;
        // 每个间隙同时记下其中发生的 GC 次数（Boehm 只有 0 代，count 就是全量次数），
        // 这样 GAP 行可以直接回答“这段墙钟里有没有回收”。
        private static int gapLastGc = -1;
        private static int[] gapGc = new int[GapSlots];
        private static readonly List<string> gapCamNames = new List<string>();
        // 相机回调成对埋点：进入用 3/4/5，返回用 +10（13/14/15），所以名字表要覆盖到 15。
        private static readonly string[] gapMarkNames =
        {
            "update-end", "beforeRender-in", "beforeRender-out", "preCull", "preRender", "postRender",
            "6", "7", "8", "9", "10", "11", "12",
            "preCull-out", "preRender-out", "postRender-out"
        };

        private static string GapMarkName(int id)
        {
            if (id >= 0 && id < gapMarkNames.Length) return gapMarkNames[id];
            return "#" + id;
        }

        private static int GapCamIndex(Camera camera)
        {
            if (camera == null) return -1;
            int id = camera.GetInstanceID();
            for (int i = 0; i < gapCamNames.Count; i++)
                if (gapCamNames[i].StartsWith(id + "|")) return i;
            gapCamNames.Add(id + "|" + camera.name);
            return gapCamNames.Count - 1;
        }

        private static string GapCamName(int idx)
        {
            if (idx < 0 || idx >= gapCamNames.Count) return "-";
            string s = gapCamNames[idx];
            int bar = s.IndexOf('|');
            return bar < 0 ? s : s.Substring(bar + 1);
        }

        // 每次回调进入/返回都调这里：把"上一个回调到这次回调"的间隔记进 8 槽。
        internal static void GapMark(int markId, Camera camera)
        {
            long now = Stopwatch.GetTimestamp();
            int cam = GapCamIndex(camera);
            int gcNow = GC.CollectionCount(0);
            if (gapLastId >= 0)
            {
                long ms = (now - gapLastTick) * 1000L / Stopwatch.Frequency;
                int slot = -1;
                for (int i = 0; i < GapSlots; i++) if (gapMs[i] == 0L) { slot = i; break; }
                if (slot < 0)
                {
                    slot = 0;
                    for (int i = 1; i < GapSlots; i++) if (gapMs[i] < gapMs[slot]) slot = i;
                }
                if (ms > gapMs[slot])
                {
                    gapMs[slot] = ms; gapFrom[slot] = gapLastId; gapTo[slot] = markId; gapCam[slot] = cam;
                    gapGc[slot] = gcNow >= 0 && gapLastGc >= 0 ? gcNow - gapLastGc : -1;
                }
            }
            gapLastTick = now; gapLastId = markId; gapLastCam = cam; gapLastGc = gcNow;
        }

        internal static void GapReset()
        {
            for (int i = 0; i < GapSlots; i++) { gapMs[i] = 0L; gapFrom[i] = -1; gapTo[i] = -1; gapCam[i] = -1; gapGc[i] = -1; }
            gapLastTick = Stopwatch.GetTimestamp(); gapLastId = -1; gapLastCam = -1;
            gapLastGc = GC.CollectionCount(0);
        }

        internal static string GapSummary()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder(400);
            for (int n = 0; n < 3; n++)
            {
                int best = -1;
                for (int i = 0; i < GapSlots; i++)
                    if (gapMs[i] > 0 && (best < 0 || gapMs[i] > gapMs[best])) best = i;
                if (best < 0) break;
                sb.Append(" GAP ms=").Append(gapMs[best])
                  .Append(" from=").Append(GapMarkName(gapFrom[best]))
                  .Append(" to=").Append(GapMarkName(gapTo[best]))
                  .Append(" cam=").Append(GapCamName(gapCam[best]))
                  .Append(" gc=").Append(gapGc[best] < 0 ? "?" : gapGc[best].ToString());
                gapMs[best] = 0L;
            }
            return sb.ToString();
        }

        // ---------- 2) 订阅者计时 ----------
        private sealed class HookTiming { public MethodInfo method; public long ticks; public long calls; public string cam; }
        private static readonly List<HookTiming> hookTimings = new List<HookTiming>();

        internal static bool InstallHookTimers(IEtgDiagnosticsSink sink, ref int hookCount)
        {
            string list = "HOOKS-LIST";
            try
            {
                list += " count=" + CountHooks(typeof(Application), "onBeforeRender")
                    + "/" + CountHooks(typeof(Camera), "onPreCull")
                    + "/" + CountHooks(typeof(Camera), "onPreRender")
                    + "/" + CountHooks(typeof(Camera), "onPostRender");
                list += " types=" + HookNames(typeof(Application), "onBeforeRender")
                    + "," + HookNames(typeof(Camera), "onPreCull")
                    + "," + HookNames(typeof(Camera), "onPreRender")
                    + "," + HookNames(typeof(Camera), "onPostRender");
                sink.LogBoth(list);
                WrapCameraEvent("onPreCull", 3, sink, ref hookCount);
                WrapCameraEvent("onPreRender", 4, sink, ref hookCount);
                WrapCameraEvent("onPostRender", 5, sink, ref hookCount);
                return true;
            }
            catch (Exception ex)
            {
                sink.LogBoth("HOOKS-FAIL ex=" + ex.GetType().Name + " msg=" + ex.Message);
                return false;
            }
        }

        private static FieldInfo EventField(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }

        private static int CountHooks(Type type, string name)
        {
            Delegate d = EventField(type, name) == null ? null : EventField(type, name).GetValue(null) as Delegate;
            return d == null ? 0 : d.GetInvocationList().Length;
        }

        private static string HookNames(Type type, string name)
        {
            Delegate d = EventField(type, name) == null ? null : EventField(type, name).GetValue(null) as Delegate;
            if (d == null) return "-";
            Delegate[] list = d.GetInvocationList();
            System.Text.StringBuilder sb = new System.Text.StringBuilder(120);
            for (int i = 0; i < list.Length && i < 6; i++)
            {
                if (i > 0) sb.Append('+');
                sb.Append(list[i].Method.DeclaringType.Name).Append('.').Append(list[i].Method.Name);
            }
            return sb.ToString();
        }

        private static void WrapCameraEvent(string fieldName, int markId, IEtgDiagnosticsSink sink, ref int hookCount)
        {
            FieldInfo field = EventField(typeof(Camera), fieldName);
            if (field == null) { sink.LogBoth("HOOKS-FAIL field=" + fieldName); return; }
            Delegate existing = field.GetValue(null) as Delegate;
            if (existing == null) return;
            Delegate[] list = existing.GetInvocationList();
            Camera.CameraCallback combined = null;
            for (int i = 0; i < list.Length; i++)
            {
                Camera.CameraCallback handler = list[i] as Camera.CameraCallback;
                if (handler == null) continue;
                Camera.CameraCallback wrapped = WrapCameraHandler(handler, markId);
                combined = combined == null ? wrapped : (Camera.CameraCallback)Delegate.Combine(combined, wrapped);
                hookCount++;
            }
            if (combined != null) field.SetValue(null, combined);
        }

        private static Camera.CameraCallback WrapCameraHandler(Camera.CameraCallback handler, int markId)
        {
            return delegate(Camera camera)
            {
                GapMark(markId, camera);
                long start = Stopwatch.GetTimestamp();
                handler(camera);
                RecordHook(handler.Method, Stopwatch.GetTimestamp() - start, camera);
                GapMark(markId + 10, camera);
            };
        }

        private static void RecordHook(MethodInfo method, long delta, Camera camera)
        {
            for (int i = 0; i < hookTimings.Count; i++)
            {
                if (hookTimings[i].method != method) continue;
                hookTimings[i].ticks += delta; hookTimings[i].calls++;
                if (camera != null) hookTimings[i].cam = camera.name;
                return;
            }
            HookTiming fresh = new HookTiming { method = method, ticks = delta, calls = 1, cam = camera != null ? camera.name : "-" };
            hookTimings.Add(fresh);
        }

        internal static void HookReset()
        {
            for (int i = 0; i < hookTimings.Count; i++) { hookTimings[i].ticks = 0; hookTimings[i].calls = 0; }
        }

        internal static string HookSummary(out double totalMs)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder(400);
            long sum = 0;
            for (int i = 0; i < hookTimings.Count; i++)
            {
                long t = hookTimings[i].ticks;
                sum += t;
                double ms = t * 1000.0 / Stopwatch.Frequency;
                if (ms < 1.0) continue;
                sb.Append(" hook ").Append(hookTimings[i].method.DeclaringType.Name).Append('.').Append(hookTimings[i].method.Name)
                  .Append(" ms=").Append(ms.ToString("0.0"))
                  .Append(" cam=").Append(hookTimings[i].cam ?? "-");
            }
            totalMs = sum * 1000.0 / Stopwatch.Frequency;
            return sb.ToString();
        }
    }
}
