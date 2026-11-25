using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private GUIStyle teamNameStyle;
        private GUIStyle teamValueStyle;
        // 用户需求（2026-09-21）：队伍列表里"名字后面"那一列的延迟样式（同字号，左对齐）。
        private GUIStyle teamLatencyStyle;

        // Screen-space top-left of the game's rendered area.  GUI coordinates
        // grow downward while Camera.pixelRect is bottom-up, hence the flip.
        private Vector2 HudOrigin()
        {
            Camera camera = Camera.main;
            if (camera == null) return Vector2.zero;
            Rect pixels = camera.pixelRect;
            if (pixels.width <= 0f || pixels.height <= 0f) return Vector2.zero;
            return new Vector2(pixels.x, Screen.height - pixels.yMax);
        }

        // World point -> GUI point for the gameplay viewport.  A window whose
        // aspect does not match the render resolution is letterboxed, so the
        // camera's own viewport mapping and pixel rect are both needed; raw
        // Screen coordinates put overlays inside the black bars.
        private static bool WorldToHud(Camera camera, Vector3 world, out Vector2 hud)
        {
            hud = Vector2.zero;
            if (camera == null) return false;
            Vector3 viewport = camera.WorldToViewportPoint(world);
            if (viewport.z < 0f) return false;
            Rect pixels = camera.pixelRect;
            if (pixels.width <= 0f || pixels.height <= 0f) return false;
            hud = new Vector2(pixels.x + viewport.x * pixels.width,
                Screen.height - pixels.yMax + (1f - viewport.y) * pixels.height);
            return true;
        }

        // Steam persona names can be arbitrary length; the team HUD reserves
        // ~76px for the name before the health value, so trim to what fits.
        private static string FitHudLabel(string name)
        {
            return FitHudLabel(name, 11);
        }

        // 用户需求（2026-09-21）：延迟列占掉名字右侧空间后，名字要按可用宽度收紧（队伍血条传 9）。
        private static string FitHudLabel(string name, int maxChars)
        {
            if (string.IsNullOrEmpty(name)) return name;
            if (name.Length <= maxChars) return name;
            if (maxChars > 0 && char.IsHighSurrogate(name[maxChars - 1])
                && char.IsLowSurrogate(name[maxChars])) maxChars--;
            return name.Substring(0, maxChars) + "…";
        }

        // One color per player slot, used by the team HUD in the top-left
        // corner and by the small marker above each teammate's head, so a
        // player can be matched between the two at a glance.  Slots 1-3 keep
        // the ghost colors the mod already used for remote bodies; slot 0 (the
        // host / P1) gets green, which no ghost ever wears.
        internal static Color SlotColor(int slot)
        {
            switch (slot)
            {
                case 1: return new Color(0.40f, 0.90f, 1.00f);  // P2 cyan
                case 2: return new Color(1.00f, 0.85f, 0.30f);  // P3 yellow
                case 3: return new Color(1.00f, 0.45f, 0.70f);  // P4 pink
                default: return new Color(0.50f, 0.95f, 0.45f); // P1 green
            }
        }


        // 分辨率自适应（用户要求 2026-09-20）：左上角队伍血条/提示这套 HUD 原来是**写死的像素**
        // （12/76/6/90/48…、fontSize 12/11），在 720p 上挤成一团、在 4K 上小到看不清。
        // 统一按屏幕高度相对 1080p 缩放，并**只放大不缩小**（钳制在 [1, 2.25]：1080p 及以下保持原样，避免小分辨率把 HUD 缩到看不清）：既保住 1080p 的原始观感，
        // 又不让极端分辨率把 HUD 放大到遮住游戏。
        private float hudScale = -1f;

        // 队伍血条**实际**画到的下沿（GUI 坐标，相对屏幕顶）。掉落物信息卡按它定位（用户 2026-09-21：
        // "两个方框上下排列"）；没画过时为 0。
        internal float TeamVitalsBottom()
        {
            return teamVitalsBottom;
        }

        private float teamVitalsBottom;

        // Native controls use tile scaling and animated motion groups. Their
        // actual IMGUI-space bounds include the rows below the hearts too.
        private bool NativeHealthBottom(out float bottom)
        {
            bottom = 0f;
            GameUIRoot ui = GameUIRoot.Instance;
            if (ui == null) return false;
            Vector2 origin = HudOrigin();
            float scale = HudScale();
            Rect column = new Rect(origin.x + 12f * scale, origin.y, 160f * scale, Screen.height - origin.y);
            if (ui.heartControllers != null)
                foreach (GameUIHeartController heart in ui.heartControllers)
                    if (heart != null) IncludeNativeHudBottom(heart.GetComponent<dfPanel>(), column, ref bottom);
            if (ui.blankControllers != null)
                foreach (GameUIBlankController blanks in ui.blankControllers)
                    if (blanks != null && blanks.extantBlanks != null)
                        foreach (dfSprite blank in blanks.extantBlanks)
                            IncludeNativeHudBottom(blank, column, ref bottom);
            if (ui.p_playerKeyLabel != null)
                IncludeNativeHudBottom(ui.p_playerKeyLabel.Parent, column, ref bottom);
            if (ui.p_playerCoinLabel != null)
                IncludeNativeHudBottom(ui.p_playerCoinLabel.Parent, column, ref bottom);
            if (ui.p_specialKeySprite != null)
                IncludeNativeHudBottom(ui.p_specialKeySprite.Parent, column, ref bottom);
            return bottom > origin.y;
        }

        private static void IncludeNativeHudBottom(dfControl control, Rect column, ref float bottom)
        {
            if (control == null || !control.IsVisible || !control.enabled
                || !control.gameObject.activeInHierarchy || control.Opacity <= 0f) return;
            Rect rect = control.GetScreenRect();
            if (rect.width <= 1f || rect.height <= 1f || !rect.Overlaps(column)) return;
            bottom = Mathf.Max(bottom, rect.yMax);
        }

        private float HudScale()
        {
            float wanted = Mathf.Clamp(Screen.height / 1080f, 1f, 2.25f);
            if (Mathf.Abs(wanted - hudScale) > 0.001f)
            {
                hudScale = wanted;
                teamNameStyle = null;   // 字体大小变了，样式必须重建
                teamLatencyStyle = null;
            }
            return Mathf.Clamp(hudScale, 1f, 2.25f);
        }

        // 用户需求（2026-09-22）：证明四端显示的是**同一份** Host 权威数据。有界输出：每 5s 一行。
        private readonly float[] pingRowProbe = new float[4] { -1f, -1f, -1f, -1f };
        private readonly string[] pingRowText = new string[4];
        private int pingVisibleMask;
        private float nextPingProbeAt;

        private void LogPingRows()
        {
            if (Time.unscaledTime < nextPingProbeAt) return;
            nextPingProbeAt = Time.unscaledTime + 5f;
            LogBoth("HUD-PING role=" + (IsClient ? "client" : "host")
                + " s0=" + ((pingVisibleMask & 1) != 0 ? pingRowText[0] : "--")
                + " s1=" + ((pingVisibleMask & 2) != 0 ? pingRowText[1] : "--")
                + " s2=" + ((pingVisibleMask & 4) != 0 ? pingRowText[2] : "--")
                + " s3=" + ((pingVisibleMask & 8) != 0 ? pingRowText[3] : "--")
                + " visible=" + pingVisibleMask + " own=" + mySlot
                + " local[" + PingText(LocalPingMs(0)) + "," + PingText(LocalPingMs(1)) + ","
                + PingText(LocalPingMs(2)) + "," + PingText(LocalPingMs(3)) + "]"
                + " table[" + PingText(DisplayedPingMs(0)) + "," + PingText(DisplayedPingMs(1)) + ","
                + PingText(DisplayedPingMs(2)) + "," + PingText(DisplayedPingMs(3)) + "]"
                + " " + PingChainProbe());
        }

        private static string PingText(float value)
        {
            return value < 0f ? "--" : Mathf.RoundToInt(value) + "ms";
        }

        private bool IsBlockingOverlayUiOpen()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool gamePaused = gm != null && gm.IsPaused;
            bool minimapFullscreen = Minimap.HasInstance && Minimap.Instance != null && Minimap.Instance.IsFullscreen;
            bool ammonomiconOpen = AmmonomiconController.HasInstance && AmmonomiconController.Instance != null
                && (AmmonomiconController.Instance.IsOpen || AmmonomiconController.Instance.IsOpening);
            return OverlayGateRules.ShouldSuppressWorldHudOverlay(
                gamePaused, personalPauseActive, minimapFullscreen, ammonomiconOpen);
        }

        private void DrawTeamVitals()
        {
            teamVitalsBottom = 0f;
            pingVisibleMask = 0;
            GameManager gm = GameManager.Instance;
            GameUIRoot ui = GameUIRoot.Instance;
            if (!sessionStarted || gm == null || gm.IsFoyer || gm.IsLoadingLevel || GameManager.IsBossIntro
                || gm.IsPaused || settlementVisible || gameOverRequested
                || ui == null || !ui.IsCoreUIVisible() || ui.Manager == null || !ui.Manager.enabled
                || ui.Manager.RenderCamera == null || !ui.Manager.RenderCamera.enabled
                || playerVitals.Count == 0) return;
            float scale = HudScale();
            if (teamNameStyle == null)
            {
                float fontScale = hudScale > 0f ? hudScale : HudScale();
                teamNameStyle = new GUIStyle(GUI.skin.label);
                teamNameStyle.fontSize = Mathf.RoundToInt(12f * fontScale);
                teamNameStyle.normal.textColor = Color.white;
                teamValueStyle = new GUIStyle(teamNameStyle);
                // 用户 2026-09-21：血条数字要与"名字后面的延迟"**同一列对齐**（原先右对齐、贴到 170 太靠右）。
                teamValueStyle.alignment = TextAnchor.UpperLeft;
                teamValueStyle.fontSize = Mathf.RoundToInt(11f * fontScale);
                teamLatencyStyle = new GUIStyle(teamNameStyle);
                teamLatencyStyle.fontSize = Mathf.RoundToInt(11f * fontScale);
            }
            // Anchor to the gameplay viewport, not to the raw screen: a
            // window whose aspect does not match the render resolution is
            // letterboxed, and absolute coordinates would draw the team HUD
            // inside the black bars instead of over the game.
            Vector2 origin = HudOrigin();
            float y = origin.y + 108f * scale;
            // 分辨率自适应（用户 2026-09-21）：能量到原生血条就锚在它下面，量不到才用写死的 108。
            float nativeBottom;
            if (NativeHealthBottom(out nativeBottom))
                y = nativeBottom + 6f * scale;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                PlayerVitals vitals;
                if (!playerVitals.TryGetValue(slot, out vitals)) continue;
                bool local = slot == mySlot;
                bool connected = local || remotePlayers.ContainsKey(slot);
                string name = FitHudLabel(DisplayName(slot));
                // "P2 name" in the slot's own color: the number is always
                // readable even when two players pick the same character or a
                // name is missing, and the color matches the head marker.
                // 名字因此收紧到 9 个字符，健康值列右移到 x+170，给延迟腾出 `x+112` 这一列。
                string label = "P" + (slot + 1) + (name == "P" + (slot + 1) ? "" : " " + FitHudLabel(name, 9));
                Color beforeRow = GUI.color;
                GUI.color = SlotColor(slot);
                GUI.Label(new Rect(origin.x + 12f * scale, y, 100f * scale, 19f * scale), label, teamNameStyle);
                GUI.color = beforeRow;
                // 用户需求（2026-09-22，Host 权威）：B/C/D 只测"自己 ↔ 主机"的 RTT，主机把四端数值
                // **每 5s 广播一次**；四端一律显示主机广播的那份 ⇒ 数值来源一致。
                // 主机自己那一行没有"到主机"的链路，仍是 `--`；表里缺的槽位（未连接/超时）也是 `--`。
                // #361：主机也读自己**已发布**的那份表（发布时冻结的四个值），客户端读收到的同一份表；
                // 无表/未知/过期一律 `--`，不再回退到本端自己测的 RTT（那会让同一槽位在不同屏幕上不同源）。
                float latencyMs = DisplayedPingMs(slot);
                if (pingRowText[slot] == null || pingRowProbe[slot] != latencyMs)
                {
                    pingRowProbe[slot] = latencyMs;
                    pingRowText[slot] = PingText(latencyMs);
                }
                pingVisibleMask |= 1 << slot;
                Color beforeLatency = GUI.color;
                GUI.color = latencyMs < 0f
                    ? new Color(0.65f, 0.65f, 0.65f)
                    : latencyMs > 300f ? new Color(1f, 0.45f, 0.4f)
                    : latencyMs > 150f ? new Color(1f, 0.85f, 0.35f)
                    : new Color(0.85f, 1f, 0.85f);
                GUI.Label(new Rect(origin.x + 112f * scale, y, 56f * scale, 19f * scale), pingRowText[slot], teamLatencyStyle);
                GUI.color = beforeLatency;
                y += 19f * scale;
                Color before = GUI.color;
                GUI.color = new Color(0.12f, 0.12f, 0.12f, 0.8f);
                GUI.DrawTexture(new Rect(origin.x + 12f * scale, y, 76f * scale, 6f * scale), Texture2D.whiteTexture);
                GUI.color = connected ? new Color(0.9f, 0.2f, 0.24f) : Color.gray;
                GUI.DrawTexture(new Rect(origin.x + 12f * scale, y,
                    76f * Mathf.Clamp01(vitals.health / Mathf.Max(0.5f, vitals.maximum)) * scale, 6f * scale),
                    Texture2D.whiteTexture);
                GUI.color = before;
                string value = connected ? vitals.health.ToString("0.#") + "/" + vitals.maximum.ToString("0.#") : "--";
                if (IsCoopDown(slot)) value = "倒地";
                GUI.Label(new Rect(origin.x + 112f * scale, y - 6f * scale, 60f * scale, 18f * scale), value, teamValueStyle);
                GUI.color = new Color(0.28f, 0.78f, 0.96f);
                for (int shield = 0; shield < Mathf.Min(12, Mathf.CeilToInt(vitals.armor)); shield++)
                    GUI.DrawTexture(new Rect(origin.x + (12f + shield * 6f) * scale, y + 9f * scale, 4f * scale, 4f * scale), Texture2D.whiteTexture);
                GUI.color = before;
                y += 23f * scale;
            }
            // 记下这一帧真的画到哪儿：掉落物信息卡按它往下排（`TeamVitalsBottom()`）。
            teamVitalsBottom = y - origin.y;
            // #362：全部可见行取值之后再记一行，避免第一行触发限速日志时后几行还是上一帧的值。
            LogPingRows();
        }

    }
}
