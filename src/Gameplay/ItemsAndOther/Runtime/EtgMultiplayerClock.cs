using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class HudClock
    {
        private GUIStyle systemClockStyle;
        private sealed class ClockTailState
        {
            internal readonly char[] systemClockBuffer = "  00:00:00.000".ToCharArray();
            internal long systemClockMillis = -1;
            internal char systemClockRole;
            internal string systemClockText;
            internal bool drawingClockAboveSeqPast;
        }
        private readonly ClockTailState clockTailState = new ClockTailState();

        internal void Draw(bool overlayVisible, bool suppressSystemClock, bool sessionStarted, bool hosting, VersionBadge versionBadgeTailState)
        {
            if (overlayVisible && !clockTailState.drawingClockAboveSeqPast) return;
            if (suppressSystemClock || Event.current == null || Event.current.type != EventType.Repaint
                || Screen.width < 132 || Screen.height < 32) return;
            DrawSystemClockAt(DateTimeOffset.Now, sessionStarted, hosting, versionBadgeTailState);
        }

        internal void DrawAboveSeqPast(bool overlayVisible, bool suppressSystemClock, bool sessionStarted, bool hosting, VersionBadge versionBadgeTailState)
        {
            clockTailState.drawingClockAboveSeqPast = true;
            try { Draw(overlayVisible, suppressSystemClock, sessionStarted, hosting, versionBadgeTailState); }
            finally { clockTailState.drawingClockAboveSeqPast = false; }
        }

        private void DrawSystemClockAt(DateTimeOffset now, bool sessionStarted, bool hosting, VersionBadge versionBadgeTailState)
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
            char role = sessionStarted ? (hosting ? 'H' : 'C') : '\0';
            long millis = now.TimeOfDay.Ticks / TimeSpan.TicksPerMillisecond;
            if (clockTailState.systemClockMillis != millis || clockTailState.systemClockRole != role)
            {
                clockTailState.systemClockBuffer[0] = role;
                WriteClockPair(2, now.Hour);
                WriteClockPair(5, now.Minute);
                WriteClockPair(8, now.Second);
                int fraction = now.Millisecond;
                clockTailState.systemClockBuffer[11] = (char)('0' + fraction / 100);
                WriteClockPair(12, fraction % 100);
                int start = role == '\0' ? 2 : 0;
                clockTailState.systemClockText = new string(clockTailState.systemClockBuffer, start, clockTailState.systemClockBuffer.Length - start);
                clockTailState.systemClockMillis = millis;
                clockTailState.systemClockRole = role;
            }
            Matrix4x4 matrix = GUI.matrix;
            Color color = GUI.color, content = GUI.contentColor;
            int depth = GUI.depth;
            try
            {
                GUI.matrix = Matrix4x4.identity;
                GUI.depth = -10000;
                // #389：原生 MetaCurrencyPanel（前厅/暂停页的钥匙图标 + 计数）占着右上角时整体下移；
                // hudCornerShift 为 0（原生不占位）时，位置与用户 2026-10-06 接受的原位逐像素相同。
                Rect bounds = new Rect(Screen.width - HudCornerGeometry.HudClockLeftInset,
                    HudCornerGeometry.HudClockTop + versionBadgeTailState.hudCornerShift,
                    HudCornerGeometry.HudClockWidth, HudCornerGeometry.HudClockHeight);
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.DrawTexture(bounds, Texture2D.whiteTexture);
                GUI.color = GUI.contentColor = Color.white;
                GUI.Label(bounds, clockTailState.systemClockText, systemClockStyle);
            }
            finally
            {
                GUI.matrix = matrix;
                GUI.color = color;
                GUI.contentColor = content;
                GUI.depth = depth;
            }
        }

        private void WriteClockPair(int index, int value)
        {
            clockTailState.systemClockBuffer[index] = (char)('0' + value / 10);
            clockTailState.systemClockBuffer[index + 1] = (char)('0' + value % 10);
        }
    }
}
