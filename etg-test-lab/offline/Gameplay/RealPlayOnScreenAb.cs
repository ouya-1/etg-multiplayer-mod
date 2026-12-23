using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

// #23 tests-only ONSCREEN A/B: on client B only, hide/show the replicated enemy-bullet
// sprite renderer every 30 s and record the renderer identity that was switched. It never
// changes a GameObject, collider, rigidbody, projectile count, damage or effect child; it only
// flips tk2dSprite.renderer.enabled. The OFF frame rows are excluded from the main metric by
// the analyzer, so the per-frame enforcement needed to catch newly replicated bullets cannot
// contaminate the ON baseline.
public sealed partial class RealPlayProbe
{
    private static readonly bool onScreenAbEnabled =
        Environment.GetEnvironmentVariable("ETGM_ONSCREEN_AB") == "1";
    private const float OnScreenAbReadySeconds = 10f;
    private const float OnScreenAbSegmentSeconds = 30f;
    private const int OnScreenAbSegments = 6;

    private bool osInstalled, osFinished;
    private StreamWriter osSegments, osRenderers;
    private int osSegment, osFrames;
    private float osReadySince = -1f, osSegmentStart;
    private bool osOn;
    private readonly List<int> osBulletCounts = new List<int>();
    private readonly List<int> osReplicaCounts = new List<int>();
    private readonly List<float> osOnScreen = new List<float>();
    private readonly Dictionary<int, Renderer> osDisabled = new Dictionary<int, Renderer>();
    private readonly Dictionary<int, bool> osWasEnabled = new Dictionary<int, bool>();
    private readonly Dictionary<int, int> osRendererProjectile = new Dictionary<int, int>();
    private readonly Dictionary<int, string> osRendererPaths = new Dictionary<int, string>();
    private int osRenderersDisabledTotal, osLastMissing, osLastExtra, osOffSegments;
    private bool osLastEqual = true, osAllEqual = true;

    private void OnScreenAbInstall()
    {
        if (!onScreenAbEnabled || osInstalled) return;
        try
        {
            osSegments = new StreamWriter(Path.Combine(output, "onscreen-ab-segments.tsv"), false, Encoding.UTF8);
            osSegments.WriteLine("segment\tmode\tstartSeconds\tendSeconds\tactiveSeconds\tframes\tbulletsMedian\tbulletsMax\treplicasMedian\tonScreenMean\tonScreenMin\toffRendererCount\tmissing\textra\toffSetEqual");
            osSegments.Flush();
            osRenderers = new StreamWriter(Path.Combine(output, "onscreen-ab-renderers.tsv"), false, Encoding.UTF8);
            osRenderers.WriteLine("segment\trendererInstanceId\tprojectileInstanceId\tpath\thadEnabled");
            osRenderers.Flush();
            osInstalled = true;
            WriteOnScreenAbStatus("installed");
            Log("ONSCREEN-AB installed role=" + role + " segmentSeconds=" + OnScreenAbSegmentSeconds.ToString("F0", CultureInfo.InvariantCulture));
        }
        catch (Exception e)
        {
            Log("ONSCREEN-AB install-failure " + e);
            OnScreenAbCloseWriters();
        }
    }

    private void OnScreenAbTick(int frame, float now)
    {
        if (!osInstalled || osFinished || mod == null) return;
        try
        {
            if (!GameManager.HasInstance || GameManager.Instance.IsLoadingLevel) { osReadySince = -1f; return; }
            if (!OnScreenAbTargetRole()) return;
            Dictionary<Projectile, uint> ids = OnScreenAbRemoteIds();
            if (ids == null || ids.Count == 0) return;
            if (osReadySince < 0f) osReadySince = now;
            if (now - osReadySince < OnScreenAbReadySeconds) return;
            if (osSegmentStart <= 0f) OnScreenAbStartSegment(now);

            osFrames++;
            osBulletCounts.Add(StaticReferenceManager.AllProjectiles.Count);
            osReplicaCounts.Add(ids.Count);
            if (!osOn) OnScreenAbDisableReplicas(ids);
            if ((frame % 5) == 0) OnScreenAbSampleOnScreen(ids);

            if (now - osSegmentStart >= OnScreenAbSegmentSeconds) OnScreenAbEndSegment(now, ids);
        }
        catch (Exception e)
        {
            Log("ONSCREEN-AB tick-failure " + e);
            OnScreenAbFinish();
        }
    }

    private void OnScreenAbStartSegment(float now)
    {
        osSegmentStart = now;
        osFrames = 0;
        osBulletCounts.Clear();
        osReplicaCounts.Clear();
        osOnScreen.Clear();
        osOn = (osSegment % 2) == 0;
        if (osOn) OnScreenAbRestoreDisabled();
        Log("ONSCREEN-AB segment=" + osSegment + " mode=" + (osOn ? "on" : "off") + " start=" + now.ToString("F3", CultureInfo.InvariantCulture));
    }

    private void OnScreenAbEndSegment(float now, Dictionary<Projectile, uint> ids)
    {
        float active = now - osSegmentStart;
        int bulletsMedian = OnScreenAbMedian(osBulletCounts);
        int bulletsMax = OnScreenAbMax(osBulletCounts);
        int replicasMedian = OnScreenAbMedian(osReplicaCounts);
        float onMean = 0f, onMin = 0f;
        if (osOnScreen.Count > 0)
        {
            float sum = 0f;
            onMin = 1f;
            for (int i = 0; i < osOnScreen.Count; i++)
            {
                sum += osOnScreen[i];
                if (osOnScreen[i] < onMin) onMin = osOnScreen[i];
            }
            onMean = sum / osOnScreen.Count;
        }
        int missing = 0, extra = 0;
        bool equal = true;
        if (!osOn)
        {
            OnScreenAbCompareSets(ids, out missing, out extra);
            equal = missing == 0 && extra == 0;
            osLastMissing = missing;
            osLastExtra = extra;
            osLastEqual = equal;
            osOffSegments++;
            if (!equal) osAllEqual = false;
        }
        osSegments.WriteLine(osSegment.ToString(CultureInfo.InvariantCulture) + "\t"
            + (osOn ? "on" : "off") + "\t"
            + osSegmentStart.ToString("F3", CultureInfo.InvariantCulture) + "\t"
            + now.ToString("F3", CultureInfo.InvariantCulture) + "\t"
            + active.ToString("F3", CultureInfo.InvariantCulture) + "\t"
            + osFrames.ToString(CultureInfo.InvariantCulture) + "\t"
            + bulletsMedian.ToString(CultureInfo.InvariantCulture) + "\t"
            + bulletsMax.ToString(CultureInfo.InvariantCulture) + "\t"
            + replicasMedian.ToString(CultureInfo.InvariantCulture) + "\t"
            + onMean.ToString("F4", CultureInfo.InvariantCulture) + "\t"
            + onMin.ToString("F4", CultureInfo.InvariantCulture) + "\t"
            + osDisabled.Count.ToString(CultureInfo.InvariantCulture) + "\t"
            + missing.ToString(CultureInfo.InvariantCulture) + "\t"
            + extra.ToString(CultureInfo.InvariantCulture) + "\t"
            + (equal ? "1" : "0"));
        osSegments.Flush();
        try
        {
            CaptureProbeScreenshot(Path.Combine(output, "onscreen-seg" + osSegment.ToString(CultureInfo.InvariantCulture)
                + "-" + (osOn ? "on" : "off") + ".png"));
        }
        catch (Exception e) { Log("ONSCREEN-AB screenshot-failure " + e); }
        Log("ONSCREEN-AB segment=" + osSegment + " mode=" + (osOn ? "on" : "off")
            + " frames=" + osFrames + " bulletsMedian=" + bulletsMedian + " replicasMedian=" + replicasMedian
            + " onScreenMean=" + onMean.ToString("F3", CultureInfo.InvariantCulture)
            + " disabled=" + osDisabled.Count + " missing=" + missing + " extra=" + extra + " equal=" + equal);

        if (osSegment >= OnScreenAbSegments - 1)
        {
            OnScreenAbFinish();
            return;
        }
        osSegment++;
        OnScreenAbStartSegment(now);
    }

    private void OnScreenAbDisableReplicas(Dictionary<Projectile, uint> ids)
    {
        bool wrote = false;
        foreach (KeyValuePair<Projectile, uint> pair in ids)
        {
            Projectile projectile = pair.Key;
            if (projectile == null || projectile.sprite == null || projectile.sprite.renderer == null) continue;
            Renderer renderer = projectile.sprite.renderer;
            int rendererId = renderer.GetInstanceID();
            if (osDisabled.ContainsKey(rendererId)) continue;
            bool hadEnabled = renderer.enabled;
            renderer.enabled = false;
            osDisabled[rendererId] = renderer;
            osWasEnabled[rendererId] = hadEnabled;
            osRendererProjectile[rendererId] = projectile.GetInstanceID();
            osRendererPaths[rendererId] = OnScreenAbPath(renderer.transform);
            osRenderers.WriteLine(osSegment.ToString(CultureInfo.InvariantCulture) + "\t"
                + rendererId.ToString(CultureInfo.InvariantCulture) + "\t"
                + projectile.GetInstanceID().ToString(CultureInfo.InvariantCulture) + "\t"
                + OnScreenAbEscape(osRendererPaths[rendererId]) + "\t"
                + (hadEnabled ? "1" : "0"));
            osRenderersDisabledTotal++;
            wrote = true;
        }
        if (wrote && osRenderers != null) osRenderers.Flush();
    }

    private void OnScreenAbRestoreDisabled()
    {
        foreach (KeyValuePair<int, Renderer> pair in osDisabled)
        {
            if (pair.Value == null) continue;
            bool original;
            pair.Value.enabled = osWasEnabled.TryGetValue(pair.Key, out original) ? original : true;
        }
        osDisabled.Clear();
        osWasEnabled.Clear();
        osRendererProjectile.Clear();
        osRendererPaths.Clear();
    }

    private void OnScreenAbCompareSets(Dictionary<Projectile, uint> ids, out int missing, out int extra)
    {
        HashSet<int> replicas = new HashSet<int>();
        foreach (Projectile projectile in ids.Keys)
            if (projectile != null) replicas.Add(projectile.GetInstanceID());
        HashSet<int> disabled = new HashSet<int>();
        foreach (int projectileId in osRendererProjectile.Values) disabled.Add(projectileId);
        missing = 0;
        foreach (int id in replicas) if (!disabled.Contains(id)) missing++;
        extra = 0;
        foreach (int id in disabled) if (!replicas.Contains(id)) extra++;
    }

    private void OnScreenAbSampleOnScreen(Dictionary<Projectile, uint> ids)
    {
        Camera camera = GameManager.Instance.MainCameraController == null ? null
            : GameManager.Instance.MainCameraController.Camera;
        if (camera == null) { osOnScreen.Add(0f); return; }
        int total = 0, visible = 0;
        foreach (Projectile projectile in ids.Keys)
        {
            if (projectile == null) continue;
            total++;
            Vector3 point = camera.WorldToScreenPoint(projectile.transform.position);
            if (point.z > 0f && point.x >= 0f && point.x <= Screen.width && point.y >= 0f && point.y <= Screen.height)
                visible++;
        }
        osOnScreen.Add(total == 0 ? 0f : (float)visible / total);
    }

    private bool OnScreenAbTargetRole()
    {
        try
        {
            if (!Property<bool>("IsClient")) return false;
            if (Field<bool>("hosting")) return false;
            return Field<byte>("mySlot") > 0;
        }
        catch (Exception) { return false; }
    }

    private Dictionary<Projectile, uint> OnScreenAbRemoteIds()
    {
        FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "remoteProjectileIds");
        return field == null ? null : field.GetValue(mod) as Dictionary<Projectile, uint>;
    }

    private T Property<T>(string name)
    {
        PropertyInfo property = AccessTools.Property(typeof(EtgMultiplayerPlugin), name);
        return property == null ? default(T) : (T)property.GetValue(mod, null);
    }

    private static int OnScreenAbMedian(List<int> values)
    {
        if (values == null || values.Count == 0) return 0;
        List<int> copy = new List<int>(values);
        copy.Sort();
        return copy[copy.Count / 2];
    }

    private static int OnScreenAbMax(List<int> values)
    {
        int max = 0;
        if (values != null) for (int i = 0; i < values.Count; i++) if (values[i] > max) max = values[i];
        return max;
    }

    private static string OnScreenAbPath(Transform transform)
    {
        List<string> parts = new List<string>();
        Transform current = transform;
        while (current != null)
        {
            parts.Add(current.name + "[" + current.GetSiblingIndex().ToString(CultureInfo.InvariantCulture) + "]");
            current = current.parent;
        }
        parts.Reverse();
        return string.Join("/", parts.ToArray());
    }

    private static string OnScreenAbEscape(string value)
    {
        return value == null ? "" : value.Replace("\\", "\\\\").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
    }

    private void OnScreenAbFinish()
    {
        if (!osInstalled || osFinished) return;
        OnScreenAbRestoreDisabled();
        osFinished = true;
        WriteOnScreenAbStatus("finished");
        WriteOnScreenAbReceipt();
        OnScreenAbCloseWriters();
        Log("ONSCREEN-AB finished segments=" + (osSegment + 1) + " disabledTotal=" + osRenderersDisabledTotal
            + " lastEqual=" + osLastEqual + " lastMissing=" + osLastMissing + " lastExtra=" + osLastExtra);
    }

    private void OnScreenAbCloseWriters()
    {
        try { if (osSegments != null) { osSegments.Flush(); osSegments.Close(); osSegments = null; } } catch (Exception) { }
        try { if (osRenderers != null) { osRenderers.Flush(); osRenderers.Close(); osRenderers = null; } } catch (Exception) { }
    }

    private void WriteOnScreenAbReceipt()
    {
        try
        {
            File.WriteAllText(Path.Combine(output, "onscreen-ab-receipt.json"),
                "{\"schema\":1,\"enabled\":" + (onScreenAbEnabled ? "true" : "false")
                + ",\"response\":\"\",\"segmentSeconds\":" + OnScreenAbSegmentSeconds.ToString("F0", CultureInfo.InvariantCulture)
                + ",\"segments\":" + OnScreenAbSegments.ToString(CultureInfo.InvariantCulture)
                + ",\"offSegments\":" + osOffSegments.ToString(CultureInfo.InvariantCulture)
                + ",\"offSetEqualAll\":" + (osAllEqual ? "true" : "false")
                + ",\"renderersDisabledTotal\":" + osRenderersDisabledTotal.ToString(CultureInfo.InvariantCulture)
                + ",\"lastMissing\":" + osLastMissing.ToString(CultureInfo.InvariantCulture)
                + ",\"lastExtra\":" + osLastExtra.ToString(CultureInfo.InvariantCulture)
                + ",\"role\":\"" + (role ?? "") + "\"}");
        }
        catch (Exception e) { Log("ONSCREEN-AB receipt-failure " + e); }
    }

    private void WriteOnScreenAbStatus(string state)
    {
        try
        {
            File.WriteAllText(Path.Combine(output, "onscreen-ab-status.json"),
                "{\"schema\":1,\"state\":\"" + state + "\",\"enabled\":" + (onScreenAbEnabled ? "true" : "false")
                + ",\"segmentSeconds\":" + OnScreenAbSegmentSeconds.ToString("F0", CultureInfo.InvariantCulture)
                + ",\"segments\":" + OnScreenAbSegments.ToString(CultureInfo.InvariantCulture)
                + ",\"segment\":" + osSegment.ToString(CultureInfo.InvariantCulture)
                + ",\"mode\":\"" + (osOn ? "on" : "off") + "\""
                + ",\"renderersDisabledTotal\":" + osRenderersDisabledTotal.ToString(CultureInfo.InvariantCulture)
                + ",\"lastOffSetEqual\":" + (osLastEqual ? "true" : "false")
                + ",\"lastMissing\":" + osLastMissing.ToString(CultureInfo.InvariantCulture)
                + ",\"lastExtra\":" + osLastExtra.ToString(CultureInfo.InvariantCulture) + "}");
        }
        catch (Exception) { }
    }
}
