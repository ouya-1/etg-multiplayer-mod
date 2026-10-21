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
        if (host == null)
        {
            string missing = "FRAME-WAIT-TIMEOUT label=" + label + " host=null";
            if (log != null) log(missing);
            if (fail != null) fail(missing);
            yield break;
        }
        PresentedFlag flag = new PresentedFlag();
        host.StartCoroutine(WaitOneFrame(flag));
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
    private static IEnumerator WaitOneFrame(PresentedFlag flag)
    {
        yield return new WaitForEndOfFrame();
        flag.done = true;
    }
}
