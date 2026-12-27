using UnityEngine;

namespace EtgMultiplayer
{
    // In-game text chat overlay + teammate overhead speech bubbles.
    // Pure IMGUI using UiTheme primitives; network transport & history live in CoopSignalState.
    internal sealed class CoopChatHud
    {
        internal interface IContext
        {
            bool CanOpenChat();
            bool CanDrawFeed();
            bool TryGetBubbleCamera(out Camera camera);
            bool TryGetBubbleAnchor(int slot, out Vector3 worldTop);
            float HudScale();
            int LocalSlot { get; }
            int MaxPeers { get; }
            KeyCode ChatKey { get; }
            bool IsChinese { get; }
            Color SlotColor(int slot);
            string SlotLabel(int slot);
            string DisplayName(int slot);
            int HistoryCount { get; }
            CoopSignalState.ChatMessage GetHistory(int index);
            bool TryGetChatBubble(int slot, out string text, out float age);
            bool SendChat(string text);
            void SetChatInputLock(bool locked);
        }

        private const string ControlName = "EtgmCoopChatInput";
        private const float FeedVisibleSeconds = 8.5f;
        private const float FeedFadeSeconds = 1.5f;
        private const float BubbleFadeSeconds = 1.2f;
        private const int IdleMaxVisibleMessages = 6;
        private const int OpenMaxVisibleMessages = 10;

        private bool isOpen;
        private bool focusPending;
        private int openedFrame = -1;
        private int closedFrame = -1;
        private string draft = string.Empty;

        private GUIStyle feedNameStyle;
        private GUIStyle feedBodyStyle;
        private GUIStyle bubbleStyle;
        private GUIStyle inputStyle;
        private int cachedFontSize = -1;
        private int cachedBubbleFontSize = -1;
        private Texture2D inputBgTex;

        internal bool IsOpen { get { return isOpen; } }

        internal bool IsInputActiveOrJustClosed()
        {
            return isOpen || closedFrame == Time.frameCount;
        }

        internal void ForceClose(IContext context)
        {
            if (!isOpen) return;
            CloseInternal(context);
        }

        internal void Tick(IContext context)
        {
            if (isOpen)
            {
                if (!context.CanOpenChat())
                {
                    CloseInternal(context);
                    return;
                }
                // Fallback Escape handling in Update in case OnGUI wasn't focused yet.
                if (Time.frameCount > openedFrame && Input.GetKeyDown(KeyCode.Escape))
                {
                    CloseInternal(context);
                }
                return;
            }

            if (!Application.isFocused || !context.CanOpenChat()) return;
            KeyCode key = context.ChatKey;
            if (key != KeyCode.None && Input.GetKeyDown(key))
            {
                OpenInternal(context);
            }
        }

        private void OpenInternal(IContext context)
        {
            isOpen = true;
            focusPending = true;
            draft = string.Empty;
            openedFrame = Time.frameCount;
            Input.imeCompositionMode = IMECompositionMode.On;
            context.SetChatInputLock(true);
        }

        private void CloseInternal(IContext context)
        {
            isOpen = false;
            focusPending = false;
            draft = string.Empty;
            closedFrame = Time.frameCount;
            Input.imeCompositionMode = IMECompositionMode.Auto;
            if (context != null) context.SetChatInputLock(false);
        }

        internal void Draw(IContext context)
        {
            Event ev = Event.current;
            if (ev == null) return;

            // 1. Overhead chat bubbles (Repaint only, world-space projected above player heads).
            if (ev.type == EventType.Repaint)
            {
                DrawOverheadBubbles(context);
            }

            // 2. Bottom-left chat feed + interactive input bar.
            if (!isOpen && !context.CanDrawFeed()) return;
            if (isOpen && !context.CanOpenChat())
            {
                CloseInternal(context);
                return;
            }

            float scale = context.HudScale();
            int fontSize = Mathf.Max(12, Mathf.RoundToInt(13f * scale));
            EnsureStyles(fontSize, scale);

            float marginX = 14f * scale;
            // Stay safely above the bottom-left VersionBadge (~24px high).
            float bottomY = Screen.height - 38f * scale;
            float panelWidth = Mathf.Min(420f * scale, Mathf.Max(240f * scale, Screen.width * 0.40f));
            float inputHeight = isOpen ? 28f * scale : 0f;
            float inputGap = isOpen ? 5f * scale : 0f;

            // Handle key events before GUI.TextField so Return submits (when not composing IME),
            // Escape cancels, and the opening keystroke ('T') is not inserted into the fresh field.
            if (isOpen && ev.type == EventType.KeyDown)
            {
                if (Time.frameCount == openedFrame)
                {
                    ev.Use();
                }
                else if (ev.keyCode == KeyCode.Escape)
                {
                    ev.Use();
                    CloseInternal(context);
                    GUI.FocusControl(null);
                    return;
                }
                else if ((ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)
                    && string.IsNullOrEmpty(Input.compositionString))
                {
                    ev.Use();
                    string toSend = draft;
                    CloseInternal(context);
                    GUI.FocusControl(null);
                    if (!string.IsNullOrEmpty(toSend)) context.SendChat(toSend);
                    return;
                }
            }

            float feedBottomY = bottomY - inputHeight - inputGap;
            if (ev.type == EventType.Repaint)
            {
                DrawChatFeed(context, marginX, feedBottomY, panelWidth, fontSize, scale);
            }

            if (isOpen)
            {
                Rect inputRect = new Rect(marginX, bottomY - inputHeight, panelWidth, inputHeight);
                DrawInputBox(context, inputRect, fontSize, scale);
            }
        }

        private void DrawInputBox(IContext context, Rect inputRect, int fontSize, float scale)
        {
            UiTheme.Panel(inputRect, UiTheme.Surface, UiTheme.Brass, scale, 0.94f);
            float pad = 7f * scale;
            Rect fieldRect = new Rect(inputRect.x + pad, inputRect.y + 3f * scale,
                inputRect.width - pad * 2f, inputRect.height - 6f * scale);

            GUI.SetNextControlName(ControlName);
            string updated = GUI.TextField(fieldRect, draft, CoopSignalWire.MaxChatChars, inputStyle);
            if (updated != null && updated != draft)
            {
                draft = StripControlChars(updated);
            }

            // Place the OS IME candidate window cleanly right under the input bar.
            Input.compositionCursorPos = new Vector2(fieldRect.x + 4f * scale, inputRect.yMax + 4f * scale);

            if (focusPending)
            {
                GUI.FocusControl(ControlName);
                if (GUI.GetNameOfFocusedControl() == ControlName) focusPending = false;
            }

            if (Event.current.type == EventType.Repaint && string.IsNullOrEmpty(draft)
                && string.IsNullOrEmpty(Input.compositionString))
            {
                string placeholder = context.IsChinese
                    ? "输入聊天内容 · Enter 发送 · Esc 取消"
                    : "Type a message · Enter to send · Esc to cancel";
                UiTheme.Label(fieldRect, placeholder, Mathf.Max(11, fontSize - 1),
                    UiTheme.WithAlpha(UiTheme.Faint, 0.9f), TextAnchor.MiddleLeft, false);
            }
        }

        private void DrawChatFeed(IContext context, float x, float bottomY, float width, int fontSize, float scale)
        {
            int total = context.HistoryCount;
            if (total <= 0) return;

            float now = Time.unscaledTime;
            int maxShow = isOpen ? OpenMaxVisibleMessages : IdleMaxVisibleMessages;
            int shown = 0;
            float padX = 8f * scale;
            float padY = 4f * scale;
            float rowGap = 3f * scale;
            float innerWidth = width - padX * 2f;
            float cursorY = bottomY;

            // Walk newest -> oldest so recent messages anchor neatly at the bottom.
            for (int i = total - 1; i >= 0 && shown < maxShow; i--)
            {
                CoopSignalState.ChatMessage msg = context.GetHistory(i);
                float age = now - msg.ReceivedAt;
                if (!isOpen && age >= FeedVisibleSeconds) break;

                float alpha = 1f;
                if (!isOpen && age > FeedVisibleSeconds - FeedFadeSeconds)
                {
                    alpha = Mathf.Clamp01((FeedVisibleSeconds - age) / FeedFadeSeconds);
                }

                string sender = context.DisplayName(msg.Slot);
                if (string.IsNullOrEmpty(sender)) sender = context.SlotLabel(msg.Slot);
                string prefix = sender + ": ";

                GUIContent prefixContent = new GUIContent(prefix);
                float prefixWidth = Mathf.Min(innerWidth * 0.45f, feedNameStyle.CalcSize(prefixContent).x);
                float bodyWidth = Mathf.Max(60f * scale, innerWidth - prefixWidth);
                GUIContent bodyContent = new GUIContent(msg.Text);
                float bodyHeight = Mathf.Max(fontSize + 4f * scale, feedBodyStyle.CalcHeight(bodyContent, bodyWidth));
                float rowHeight = bodyHeight + padY * 2f;
                cursorY -= rowHeight;

                Rect rowRect = new Rect(x, cursorY, width, rowHeight);
                Color slotColor = context.SlotColor(msg.Slot);
                Color bg = UiTheme.WithAlpha(isOpen ? UiTheme.Band : UiTheme.Backdrop, (isOpen ? 0.86f : 0.68f) * alpha);
                UiTheme.Fill(rowRect, bg);
                UiTheme.Fill(new Rect(rowRect.x, rowRect.y, 3f * scale, rowRect.height), UiTheme.WithAlpha(slotColor, 0.95f * alpha));

                Color prevNameColor = feedNameStyle.normal.textColor;
                Color prevBodyColor = feedBodyStyle.normal.textColor;
                feedNameStyle.normal.textColor = UiTheme.WithAlpha(slotColor, alpha);
                feedBodyStyle.normal.textColor = UiTheme.WithAlpha(UiTheme.Ink, alpha);

                GUI.Label(new Rect(rowRect.x + padX, rowRect.y + padY, prefixWidth, bodyHeight), prefixContent, feedNameStyle);
                GUI.Label(new Rect(rowRect.x + padX + prefixWidth, rowRect.y + padY, bodyWidth, bodyHeight), bodyContent, feedBodyStyle);

                feedNameStyle.normal.textColor = prevNameColor;
                feedBodyStyle.normal.textColor = prevBodyColor;

                cursorY -= rowGap;
                shown++;
            }
        }

        private void DrawOverheadBubbles(IContext context)
        {
            Camera camera;
            if (!context.TryGetBubbleCamera(out camera) || camera == null) return;

            float scale = context.HudScale();
            int fontSize = Mathf.Max(12, Mathf.RoundToInt(13f * scale));
            EnsureBubbleStyle(fontSize);

            Rect pixels = camera.pixelRect;
            Rect hud = new Rect(pixels.x, Screen.height - pixels.yMax, pixels.width, pixels.height);
            float maxBubbleWidth = Mathf.Min(210f * scale, hud.width * 0.32f);
            float padX = 8f * scale;
            float padY = 4f * scale;
            float headOffsetY = 14f * scale;

            int maxSlot = context.MaxPeers;
            for (int slot = 0; slot <= maxSlot; slot++)
            {
                string text;
                float age;
                if (!context.TryGetChatBubble(slot, out text, out age)) continue;

                Vector3 worldTop;
                if (!context.TryGetBubbleAnchor(slot, out worldTop)) continue;

                Vector3 screenPos = camera.WorldToScreenPoint(worldTop);
                if (screenPos.z <= 0f) continue;

                float guiX = screenPos.x;
                float guiY = Screen.height - screenPos.y;
                if (guiX < hud.xMin - 40f * scale || guiX > hud.xMax + 40f * scale
                    || guiY < hud.yMin - 40f * scale || guiY > hud.yMax + 40f * scale) continue;

                float remaining = CoopSignalState.ChatBubbleSeconds - age;
                float alpha = remaining < BubbleFadeSeconds ? Mathf.Clamp01(remaining / BubbleFadeSeconds) : 1f;
                if (alpha <= 0.02f) continue;

                GUIContent content = new GUIContent(text);
                Vector2 singleLine = bubbleStyle.CalcSize(content);
                float textWidth = Mathf.Min(maxBubbleWidth - padX * 2f, Mathf.Max(24f * scale, singleLine.x + 2f * scale));
                float textHeight = Mathf.Max(fontSize + 3f * scale, bubbleStyle.CalcHeight(content, textWidth));
                float boxW = textWidth + padX * 2f;
                float boxH = textHeight + padY * 2f;

                float left = Mathf.Clamp(guiX - boxW * 0.5f, hud.xMin + 6f * scale, hud.xMax - boxW - 6f * scale);
                float top = Mathf.Clamp(guiY - headOffsetY - boxH, hud.yMin + 6f * scale, hud.yMax - boxH - 6f * scale);
                Rect box = new Rect(left, top, boxW, boxH);

                Color slotColor = context.SlotColor(slot);
                Color borderColor = Color.Lerp(UiTheme.Brass, slotColor, 0.55f);
                UiTheme.Panel(box, UiTheme.Surface, borderColor, scale, 0.90f * alpha);

                // Small pixel pointer notch below the bubble pointing toward the speaker's head.
                float notchW = 6f * scale;
                float notchH = 4f * scale;
                float notchX = Mathf.Clamp(guiX - notchW * 0.5f, box.x + 6f * scale, box.xMax - notchW - 6f * scale);
                UiTheme.Fill(new Rect(notchX, box.yMax, notchW, notchH), UiTheme.WithAlpha(borderColor, 0.90f * alpha));

                Color prevColor = bubbleStyle.normal.textColor;
                bubbleStyle.normal.textColor = UiTheme.WithAlpha(UiTheme.Ink, alpha);
                GUI.Label(new Rect(box.x + padX, box.y + padY, textWidth, textHeight), content, bubbleStyle);
                bubbleStyle.normal.textColor = prevColor;
            }
        }

        private void EnsureStyles(int fontSize, float scale)
        {
            if (feedNameStyle != null && cachedFontSize == fontSize) return;
            cachedFontSize = fontSize;

            feedNameStyle = new GUIStyle(GUI.skin.label);
            feedNameStyle.fontSize = fontSize;
            feedNameStyle.fontStyle = FontStyle.Bold;
            feedNameStyle.alignment = TextAnchor.UpperLeft;
            feedNameStyle.wordWrap = false;
            feedNameStyle.clipping = TextClipping.Clip;
            feedNameStyle.padding = new RectOffset(0, 0, 0, 0);
            feedNameStyle.margin = new RectOffset(0, 0, 0, 0);

            feedBodyStyle = new GUIStyle(GUI.skin.label);
            feedBodyStyle.fontSize = fontSize;
            feedBodyStyle.fontStyle = FontStyle.Normal;
            feedBodyStyle.alignment = TextAnchor.UpperLeft;
            feedBodyStyle.wordWrap = true;
            feedBodyStyle.padding = new RectOffset(0, 0, 0, 0);
            feedBodyStyle.margin = new RectOffset(0, 0, 0, 0);

            if (inputBgTex == null)
            {
                inputBgTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                inputBgTex.SetPixel(0, 0, new Color(0f, 0f, 0f, 0f));
                inputBgTex.Apply();
            }

            inputStyle = new GUIStyle(GUI.skin.textField);
            inputStyle.fontSize = fontSize;
            inputStyle.alignment = TextAnchor.MiddleLeft;
            inputStyle.wordWrap = false;
            inputStyle.normal.background = inputBgTex;
            inputStyle.focused.background = inputBgTex;
            inputStyle.hover.background = inputBgTex;
            inputStyle.active.background = inputBgTex;
            inputStyle.normal.textColor = UiTheme.Ink;
            inputStyle.focused.textColor = UiTheme.Ink;
            inputStyle.hover.textColor = UiTheme.Ink;
            inputStyle.active.textColor = UiTheme.Ink;
            inputStyle.padding = new RectOffset(2, 2, 1, 1);
            inputStyle.border = new RectOffset(0, 0, 0, 0);
        }

        private void EnsureBubbleStyle(int fontSize)
        {
            if (bubbleStyle != null && cachedBubbleFontSize == fontSize) return;
            cachedBubbleFontSize = fontSize;
            bubbleStyle = new GUIStyle(GUI.skin.label);
            bubbleStyle.fontSize = fontSize;
            bubbleStyle.fontStyle = FontStyle.Normal;
            bubbleStyle.alignment = TextAnchor.MiddleCenter;
            bubbleStyle.wordWrap = true;
            bubbleStyle.padding = new RectOffset(0, 0, 0, 0);
            bubbleStyle.margin = new RectOffset(0, 0, 0, 0);
        }

        private static string StripControlChars(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            for (int i = 0; i < value.Length; i++)
            {
                if (!char.IsControl(value[i])) continue;
                System.Text.StringBuilder sb = new System.Text.StringBuilder(value.Length);
                for (int j = 0; j < value.Length; j++)
                    if (!char.IsControl(value[j])) sb.Append(value[j]);
                return sb.ToString();
            }
            return value;
        }
    }
}
