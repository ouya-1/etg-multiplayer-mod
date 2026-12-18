// A-family fixture guard: never read a Unity object after it was destroyed.
//
// #80 evidence (native-80-motion-w2-gob3d2): the whole Gull hook block aborted on the first
// patch ("GULL instrumentation FAILED HarmonyException: IL Compile Error (unknown location)",
// A|B/realplay.log:11), so audio/shake/death/spawn channels were never recorded; the late
// objectExists checks read a destroyed AIActor (Unity fake-null) and reported false; the client
// "accepted frames" check ran before the product counter was copied (390 vs 0).
// #82 evidence (build/lane-82-a1/receipt-...-w1.json): LateUpdate kept polling a destroyed
// BeholsterTentacleController and threw out of get_CurrentAdds/get_IsReady; entityRetired=True
// while finalized=False; bodyHealthLast=NaN.
//
// The shared forms are deliberately small and C#5-only (the probe is compiled with
// -langversion:5): fake-null aware Alive, per-poll TryPoll, destroy-time Snapshot<T>,
// a single-writer ProbeLifecycle (finalized has exactly one definition), list write/read
// self-checks, and a per-hook installer that isolates one bad patch instead of losing the block.
// #82 can call every member from its own driver because both files compile into RealPlayProbe.dll.

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

internal static class BossPresentationProbeGuard
{
    internal const string NoSnapshot = "INVALID(fixture:no-snapshot)";
    internal const string EmptyList = "INVALID(fixture:empty-list)";
    internal const string WriteReadMismatch = "INVALID(fixture:write-read-mismatch)";

    // Unity's fake-null is what makes "obj != null" lie after Destroy. Every probe read that can
    // outlive the object must go through this pair instead of a raw reference comparison.
    internal static bool Alive(UnityEngine.Object value)
    {
        return value != null;
    }

    internal static bool Alive(object value)
    {
        if (value == null) return false;
        UnityEngine.Object unity = value as UnityEngine.Object;
        // A live Unity object compares unequal to null; a destroyed one compares equal (fake-null),
        // so "is a Unity object but == null" is exactly the destroyed case this guard exists for.
        if (unity != null) return true;
        return !(value is UnityEngine.Object);
    }

    internal static string FirstLine(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        int at = text.IndexOfAny(new char[] { '\r', '\n' });
        return at < 0 ? text : text.Substring(0, at);
    }

    internal static string Describe(Exception error)
    {
        if (error == null) return "unknown";
        string text = error.GetType().Name + ": " + FirstLine(error.Message);
        if (error.InnerException != null) text += " [: " + FirstLine(error.InnerException.Message) + "]";
        return text;
    }

    // One recorded poll fault per observation family. The observer stops polling after Retire so a
    // destroyed controller can never throw the same exception every frame (the #82 LateUpdate NRE).
    internal sealed class PollFault
    {
        internal int Errors;
        internal int Consecutive;
        // 0 = record the fault but keep polling; >0 = stop polling after this many consecutive errors.
        internal int RetireAfter;
        internal int FirstFrame = -1;
        internal string FirstLabel;
        internal string FirstError;
        internal bool Retired;
        internal string RetireSource;
        internal int RetireFrame = -1;

        internal void Retire(string source)
        {
            if (Retired) return;
            Retired = true;
            RetireSource = source;
            RetireFrame = Time.frameCount;
        }

        internal void Publish(Dictionary<string, object> row, string prefix)
        {
            row[prefix + "Errors"] = Errors;
            row[prefix + "Consecutive"] = Consecutive;
            row[prefix + "RetireAfter"] = RetireAfter;
            row[prefix + "FirstFrame"] = FirstFrame;
            row[prefix + "FirstLabel"] = FirstLabel;
            row[prefix + "FirstError"] = FirstError;
            row[prefix + "Retired"] = Retired;
            row[prefix + "RetireSource"] = RetireSource;
            row[prefix + "RetireFrame"] = RetireFrame;
        }
    }

    // Runs body once; a throw is recorded and never rethrown. Returns true when the body completed.
    internal static bool TryPoll(string label, Action body, PollFault fault)
    {
        if (body == null) return false;
        if (fault != null && fault.Retired) return false;
        try
        {
            body();
            if (fault != null) fault.Consecutive = 0;
            return true;
        }
        catch (Exception error)
        {
            if (fault != null)
            {
                if (fault.Errors == 0)
                {
                    fault.FirstFrame = Time.frameCount;
                    fault.FirstLabel = label;
                    fault.FirstError = Describe(error);
                }
                fault.Errors++;
                fault.Consecutive++;
                if (fault.RetireAfter > 0 && fault.Consecutive >= fault.RetireAfter)
                    fault.Retire(label);
            }
            return false;
        }
    }

    // Key quantities are captured while the owner is still alive. A destroyed owner keeps the last
    // captured value; a value that was never captured publishes null plus INVALID(fixture:no-snapshot)
    // instead of NaN or a fabricated default.
    internal sealed class Snapshot<T>
    {
        private bool hasValue;
        private T value;
        private int frame = -1;
        private float seconds = -1f;

        internal bool HasValue { get { return hasValue; } }
        internal T Value { get { return value; } }
        internal int Frame { get { return frame; } }
        internal float Seconds { get { return seconds; } }

        internal void Capture(T captured, float atSeconds)
        {
            value = captured;
            hasValue = true;
            frame = Time.frameCount;
            seconds = atSeconds;
        }

        internal bool TryCapture(Func<T> read, float atSeconds)
        {
            if (read == null) return false;
            try
            {
                T candidate = read();
                object boxed = candidate;
                if (boxed == null) return false;
                UnityEngine.Object unity = boxed as UnityEngine.Object;
                // A fake-null (destroyed) Unity object must never be captured as the last value.
                if (unity == null && boxed is UnityEngine.Object) return false;
                Capture(candidate, atSeconds);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        internal void Publish(Dictionary<string, object> row, string name)
        {
            if (hasValue)
            {
                row[name] = value;
                row[name + "Frame"] = frame;
                row[name + "Seconds"] = seconds;
                row[name + "Source"] = "captured-before-retire";
            }
            else
            {
                row[name] = null;
                row[name + "Invalid"] = NoSnapshot;
            }
        }
    }

    // The only definition of "finalized": Finalize(source) writes it once, Retire(source) records
    // the entity's retirement separately. Readers never derive finalized from a live object again
    // (#82 read it after the actor was destroyed and published finalized=False next to retired=True).
    internal sealed class ProbeLifecycle
    {
        private bool retired;
        private bool finalized;
        private int retireFrame = -1;
        private int finalizeFrame = -1;
        private string retireSource;
        private string finalizeSource;

        internal bool Retired { get { return retired; } }
        internal bool Finalized { get { return finalized; } }
        internal int RetireFrame { get { return retireFrame; } }
        internal int FinalizeFrame { get { return finalizeFrame; } }
        internal string RetireSource { get { return retireSource; } }
        internal string FinalizeSource { get { return finalizeSource; } }

        internal void Retire(string source)
        {
            if (retired) return;
            retired = true;
            retireSource = source;
            retireFrame = Time.frameCount;
        }

        internal void Finalize(string source)
        {
            if (finalized) return;
            finalized = true;
            finalizeSource = source;
            finalizeFrame = Time.frameCount;
            if (!retired) Retire(source);
        }

        internal void Publish(Dictionary<string, object> row)
        {
            row["entityRetired"] = retired;
            row["retiredFrame"] = retireFrame;
            row["retireSource"] = retireSource;
            row["finalized"] = finalized;
            row["finalizedFrame"] = finalizeFrame;
            row["finalizeSource"] = finalizeSource;
        }
    }

    // A written list must read back with the same row count. An empty required list is named as
    // INVALID(fixture:empty-list); a count mismatch is INVALID(fixture:write-read-mismatch).
    internal static Dictionary<string, object> WriteReadRow(string label, int writeCount, int readCount)
    {
        Dictionary<string, object> row = new Dictionary<string, object>();
        row["label"] = label;
        row["write"] = writeCount;
        row["read"] = readCount;
        // Round-trip consistency: equal counts pass even when both are zero. Whether a zero row count
        // is legal is role-specific, so the caller names its required lists (see EmptyList below).
        row["ok"] = writeCount == readCount;
        row["empty"] = writeCount == 0;
        if (writeCount != readCount) row["invalid"] = WriteReadMismatch;
        return row;
    }

    internal static bool AllWriteReadOk(List<Dictionary<string, object>> rows)
    {
        if (rows == null || rows.Count == 0) return false;
        for (int i = 0; i < rows.Count; i++)
        {
            object ok;
            if (rows[i] == null || !rows[i].TryGetValue("ok", out ok) || !Convert.ToBoolean(ok)) return false;
        }
        return true;
    }

    internal static int WriteReadFailures(List<Dictionary<string, object>> rows)
    {
        int failed = 0;
        for (int i = 0; rows != null && i < rows.Count; i++)
        {
            object ok;
            if (rows[i] == null || !rows[i].TryGetValue("ok", out ok) || !Convert.ToBoolean(ok)) failed++;
        }
        return failed;
    }

    // One failed patch must not take the other channels with it. The failure (target plus the
    // Harmony exception and its inner message) is both logged and published in the receipt.
    internal static bool TryHook(Harmony harmony, string logTag, string name, Type type, string method,
        Type[] parameters, Type patchType, string prefix, string postfix,
        List<Dictionary<string, object>> rows, Action<string> log)
    {
        string targetName = (type == null ? "?" : type.Name) + "." + method;
        string failure = null;
        MethodInfo target = null;
        if (type == null)
        {
            failure = "target-type-not-resolved";
        }
        else
        {
            try
            {
                target = parameters == null ? AccessTools.Method(type, method) : AccessTools.Method(type, method, parameters);
            }
            catch (Exception error)
            {
                failure = Describe(error);
            }
            if (failure == null && target == null) failure = "target-not-resolved";
        }
        bool applied = false;
        if (failure == null)
        {
            try
            {
                harmony.Patch(target,
                    prefix == null ? null : new HarmonyMethod(patchType, prefix),
                    postfix == null ? null : new HarmonyMethod(patchType, postfix));
                applied = true;
            }
            catch (Exception error)
            {
                failure = Describe(error);
            }
        }
        if (rows != null)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["name"] = name;
            row["target"] = targetName;
            row["applied"] = applied;
            row["error"] = failure;
            rows.Add(row);
        }
        if (log != null)
        {
            string line = logTag + " name=" + (applied ? "ok" : "fail") + " " + targetName;
            if (!applied) line += ": " + (failure == null ? "unknown" : failure);
            log(line);
        }
        return applied;
    }

    internal static int HookFailures(List<Dictionary<string, object>> rows)
    {
        int failed = 0;
        for (int i = 0; rows != null && i < rows.Count; i++)
        {
            object applied;
            if (rows[i] == null || !rows[i].TryGetValue("applied", out applied) || !Convert.ToBoolean(applied)) failed++;
        }
        return failed;
    }
}
