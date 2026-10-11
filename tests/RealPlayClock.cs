using System;
using System.Globalization;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private string probeClockText, probeClockIso, probeClockLabel;
    private GUIStyle probeClockStyle;
    private bool probeClockInitialized, ordinaryClockPrevious, useProductClock;
    private EtgMultiplayerPlugin ordinaryClockOwner;
    private FieldInfo ordinaryClockField;

    private void RefreshProbeClockOwner()
    {
        if (useProductClock)
        {
            ReleaseProbeClockOwner();
            return;
        }
        EtgMultiplayerPlugin current = EtgMultiplayerPlugin.Instance;
        if (ReferenceEquals(current, ordinaryClockOwner)) return;
        ReleaseProbeClockOwner();
        if (current == null) return;
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("suppressSystemClock",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (field == null) return;
        bool previous = (bool)field.GetValue(current);
        field.SetValue(current, true);
        ordinaryClockOwner = current;
        ordinaryClockField = field;
        ordinaryClockPrevious = previous;
    }

    private void ReleaseProbeClockOwner()
    {
        EtgMultiplayerPlugin previous = ordinaryClockOwner;
        FieldInfo field = ordinaryClockField;
        ordinaryClockOwner = null;
        ordinaryClockField = null;
        if (previous != null && field != null)
            field.SetValue(previous, ordinaryClockPrevious);
    }

    private void OnDisable()
    {
        probeClockLabel = null;
        ReleaseProbeClockOwner();
    }

    private void OnDestroy()
    {
        StopProbeClock();
    }

    private void StopProbeClock()
    {
        probeClockInitialized = false;
        probeClockLabel = null;
        ReleaseProbeClockOwner();
    }

    private void SampleProbeClock(DateTimeOffset now)
    {
        if (!probeClockInitialized) return;
        // Only the probe overlay shares this exact sample; the product samples at repaint.
        probeClockText = now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
        probeClockIso = now.ToString("o", CultureInfo.InvariantCulture);
        probeClockLabel = useProductClock ? null : (role == "A" ? "H " : "C ") + probeClockText;
        RefreshProbeClockOwner();
    }

    private void OnGUI()
    {
        if (useProductClock || !probeClockInitialized || Event.current == null || Event.current.type != EventType.Repaint
            || probeClockLabel == null || Screen.width < 132 || Screen.height < 32) return;
        RefreshProbeClockOwner();
        if (probeClockStyle == null)
        {
            probeClockStyle = new GUIStyle(GUI.skin.label);
            probeClockStyle.fontSize = 12;
            probeClockStyle.alignment = TextAnchor.MiddleRight;
            probeClockStyle.padding = new RectOffset(4, 4, 0, 0);
            probeClockStyle.wordWrap = false;
            probeClockStyle.normal.textColor = Color.white;
        }
        Matrix4x4 matrix = GUI.matrix;
        Color color = GUI.color, content = GUI.contentColor;
        int depth = GUI.depth;
        try
        {
            GUI.matrix = Matrix4x4.identity;
            GUI.depth = -10000;
            Rect bounds = new Rect(Screen.width - 126, 6, 120, 20);
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(bounds, Texture2D.whiteTexture);
            GUI.color = GUI.contentColor = Color.white;
            GUI.Label(bounds, probeClockLabel, probeClockStyle);
        }
        finally
        {
            GUI.matrix = matrix;
            GUI.color = color;
            GUI.contentColor = content;
            GUI.depth = depth;
        }
    }
}
