using System;
using System.Collections;
using System.IO;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private int captureSequence;
    [Serializable]
    private sealed class CaptureRequest
    {
        public int schema = 1, sequence, frame;
        public string name, requestedUtc;
    }
    private bool DesktopCapture { get { return Arg("-etgm-screenshot-capture") == "desktop"
        || Arg("-etgm-screenshot-capture") == "window"; } }

    private void CaptureProbeScreenshot(string path)
    {
        if (!String.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), output, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Screenshot outside owned runtime");
        CaptureProjectileVisuals(path);
        CaptureEnemyVisuals(path);
        RecordProbeCameraCapture(path);
        if (!DesktopCapture) { ScreenCapture.CaptureScreenshot(path); return; }
        string directory = Path.Combine(output, "capture-requests");
        Directory.CreateDirectory(directory);
        CaptureRequest request = new CaptureRequest {
            sequence = ++captureSequence, frame = Time.frameCount, name = Path.GetFileName(path),
            requestedUtc = DateTime.UtcNow.ToString("o")
        };
        string destination = Path.Combine(directory, request.sequence.ToString("D6") + ".json");
        File.WriteAllText(destination + ".tmp", JsonUtility.ToJson(request));
        File.Move(destination + ".tmp", destination);
        Log("CAPTURE REQUEST sequence=" + request.sequence + " name=" + request.name + " frame=" + request.frame);
    }

    private IEnumerator DrainProbeCaptures()
    {
        if (!DesktopCapture) yield break;
        yield return Wait("desktop diagnostic captures", delegate {
            for (int i = 1; i <= captureSequence; i++)
                if (!File.Exists(Path.Combine(Path.Combine(output, "captures"), i.ToString("D6") + ".json"))) return false;
            return true;
        }, 5f);
    }
}
