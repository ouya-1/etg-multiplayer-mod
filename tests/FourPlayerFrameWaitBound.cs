using System;
using System.Collections;
using System.Globalization;
using UnityEngine;

public static class FourPlayerFrameWaitBound
{
    public const float DefaultSeconds = 2f;
    private sealed class PresentedFlag { public bool done; public bool cancelled; public Exception error; }
    public static IEnumerator PresentedFrame(MonoBehaviour host, string label)
    {
        return PresentedFrame(host, label, DefaultSeconds, null, null);
    }
    public static IEnumerator PresentedFrame(MonoBehaviour host, string label, float seconds, Action<string> log, Action<string> fail)
    {
        return PresentedFrame(host, label, seconds, log, fail, null);
    }
    // #241: onPresented runs inside the waiter, immediately after the real WaitForEndOfFrame completes
    // and before the bounded wait resumes on the next Update. Capture points that must read the
    // presented frame itself (N1a lobby surface / removal notice) pass their screenshot read here; a
    // null texture is handled by the caller as a failed frame wait.
    public static IEnumerator PresentedFrame(MonoBehaviour host, string label, float seconds, Action<string> log, Action<string> fail, Action onPresented)
    {
        if (host == null)
        {
            string missing = "FRAME-WAIT-TIMEOUT label=" + label + " host=null";
            if (log != null) log(missing);
            if (fail != null) fail(missing);
            yield break;
        }
        float started = Time.realtimeSinceStartup;
        float deadline = started + seconds;
        PresentedFlag flag = new PresentedFlag();
        host.StartCoroutine(WaitOneFrame(flag, onPresented, deadline));
        while (!flag.done && flag.error == null)
        {
            if (Time.realtimeSinceStartup >= deadline) break;
            yield return null;
        }
        if (flag.error != null)
        {
            string failed = "FRAME-WAIT-CALLBACK-ERROR label=" + label
                + " " + flag.error.GetType().Name + ": " + flag.error.Message
                + " frame=" + Time.frameCount
                + " focused=" + (Application.isFocused ? "true" : "false")
                + " runInBackground=" + (Application.runInBackground ? "true" : "false")
                + " screen=" + Screen.width + "x" + Screen.height;
            if (log != null) log(failed);
            if (fail != null) fail(failed);
            yield break;
        }
        if (flag.done) yield break;
        flag.cancelled = true;
        string message = "FRAME-WAIT-TIMEOUT label=" + label
            + " waitedMs=" + ((Time.realtimeSinceStartup - started) * 1000f).ToString("F0", CultureInfo.InvariantCulture)
            + " frame=" + Time.frameCount
            + " focused=" + (Application.isFocused ? "true" : "false")
            + " runInBackground=" + (Application.runInBackground ? "true" : "false")
            + " screen=" + Screen.width + "x" + Screen.height;
        if (log != null) log(message);
        if (fail != null) fail(message);
    }
    private static IEnumerator WaitOneFrame(PresentedFlag flag, Action onPresented, float deadline)
    {
        yield return new WaitForEndOfFrame();
        if (flag.cancelled || Time.realtimeSinceStartup >= deadline)
        {
            flag.cancelled = true;
            yield break;
        }
        try { if (onPresented != null) onPresented(); }
        catch (Exception e)
        {
            flag.error = e;
            flag.done = true;
            yield break;
        }
        flag.done = true;
    }
}
