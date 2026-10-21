using System;
using System.Collections;
using System.Globalization;
using UnityEngine;

public static class FourPlayerFrameWaitBound
{
    public const float DefaultSeconds = 2f;
    private sealed class PresentedFlag { public bool done; }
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
        PresentedFlag flag = new PresentedFlag();
        host.StartCoroutine(WaitOneFrame(flag, onPresented));
        float started = Time.realtimeSinceStartup;
        float deadline = started + seconds;
        while (!flag.done)
        {
            if (Time.realtimeSinceStartup >= deadline) break;
            yield return null;
        }
        if (flag.done) yield break;
        string message = "FRAME-WAIT-TIMEOUT label=" + label
            + " waitedMs=" + ((Time.realtimeSinceStartup - started) * 1000f).ToString("F0", CultureInfo.InvariantCulture)
            + " frame=" + Time.frameCount
            + " focused=" + (Application.isFocused ? "true" : "false")
            + " runInBackground=" + (Application.runInBackground ? "true" : "false")
            + " screen=" + Screen.width + "x" + Screen.height;
        if (log != null) log(message);
        if (fail != null) fail(message);
    }
    private static IEnumerator WaitOneFrame(PresentedFlag flag, Action onPresented)
    {
        yield return new WaitForEndOfFrame();
        if (onPresented != null) onPresented();
        flag.done = true;
    }
}
