using System;
using System.Globalization;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // The probe supplies its own frame-log-aligned clock in isolated runs.
        internal bool suppressSystemClock;
        private GUIStyle systemClockStyle;

        private void DrawSystemClock()
        {
            if (suppressSystemClock || Event.current == null || Event.current.type != EventType.Repaint
                || Screen.width < 132 || Screen.height < 32) return;
            DrawSystemClockAt(DateTimeOffset.Now);
        }

        private void DrawSystemClockAt(DateTimeOffset now)
        {
            if (systemClockStyle == null)
            {
                systemClockStyle = new GUIStyle(GUI.skin.label);
                systemClockStyle.fontSize = 12;
                systemClockStyle.alignment = TextAnchor.MiddleRight;
                systemClockStyle.padding = new RectOffset(4, 4, 0, 0);
                systemClockStyle.wordWrap = false;
                systemClockStyle.normal.textColor = Color.white;
            }
            string label = (sessionStarted ? (hosting ? "H " : "C ") : "")
                + now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
            Matrix4x4 matrix = GUI.matrix;
            Color color = GUI.color, content = GUI.contentColor;
            int depth = GUI.depth;
            try
            {
                GUI.matrix = Matrix4x4.identity;
                GUI.depth = -10000;
                // #389：原生 MetaCurrencyPanel（前厅/暂停页的钥匙图标 + 计数）占着右上角时整体下移；
                // hudCornerShift 为 0（原生不占位）时，位置与用户 2026-10-06 接受的原位逐像素相同。
                Rect bounds = new Rect(Screen.width - HudClockLeftInset, HudClockTop + hudCornerShift,
                    HudClockWidth, HudClockHeight);
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.DrawTexture(bounds, Texture2D.whiteTexture);
                GUI.color = GUI.contentColor = Color.white;
                GUI.Label(bounds, label, systemClockStyle);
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
}
