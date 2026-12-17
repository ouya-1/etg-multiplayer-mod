using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class DropInfoToggleState
        {
            internal float dropInfoToggleNoticeUntil;
            internal string dropInfoToggleNoticeText;
            internal GUIStyle dropInfoToggleNoticeStyle;
        }

        private readonly DropInfoToggleState dropInfoToggleState = new DropInfoToggleState();

        private bool DropInfoEnabled
        {
            get { return cfgDropInfoEnabled == null || cfgDropInfoEnabled.Value; }
        }

        private KeyCode DropInfoToggleKey
        {
            get { return cfgDropInfoToggleKey != null ? cfgDropInfoToggleKey.Value : KeyCode.F8; }
        }

        private string DropInfoHideHintText()
        {
            KeyCode key = DropInfoToggleKey;
            if (key == KeyCode.None) return "";
            return MenuText("[" + key + "] Hide Info", "[" + key + "] 隐藏图鉴");
        }

        private void ToggleDropInfoPanelEnabled()
        {
            SetDropInfoPanelEnabled(!DropInfoEnabled);
        }

        private void SetDropInfoPanelEnabled(bool enabled)
        {
            if (cfgDropInfoEnabled != null) cfgDropInfoEnabled.Value = enabled;
            try { Config.Save(); }
            catch (Exception e) { LogBoth("保存左侧图鉴开关失败: " + e.Message); }
            KeyCode key = DropInfoToggleKey;
            dropInfoToggleState.dropInfoToggleNoticeText = enabled
                ? MenuText("Left Info Panel: ON (" + key + ")", "左侧图鉴：已开启（按 " + key + " 隐藏）")
                : MenuText("Left Info Panel: OFF (Press " + key + " to show)", "左侧图鉴：已关闭（按 " + key + " 重新开启）");
            dropInfoToggleState.dropInfoToggleNoticeUntil = Time.unscaledTime + 1.8f;
            LogBoth("DROP-INFO toggle enabled=" + enabled);
        }

        private void DrawDropInfoToggleNotice()
        {
            if (string.IsNullOrEmpty(dropInfoToggleState.dropInfoToggleNoticeText) || Time.unscaledTime >= dropInfoToggleState.dropInfoToggleNoticeUntil) return;
            if (dropInfoToggleState.dropInfoToggleNoticeStyle == null)
            {
                dropInfoToggleState.dropInfoToggleNoticeStyle = new GUIStyle(GUI.skin.box);
                dropInfoToggleState.dropInfoToggleNoticeStyle.alignment = TextAnchor.MiddleCenter;
                dropInfoToggleState.dropInfoToggleNoticeStyle.wordWrap = true;
                dropInfoToggleState.dropInfoToggleNoticeStyle.normal.textColor = UiTheme.BrassBright;
            }
            float scale = HudScale();
            dropInfoToggleState.dropInfoToggleNoticeStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(14f * scale));
            float width = Mathf.Min(420f * scale, Screen.width - 24f);
            float height = Mathf.Max(34f * scale, dropInfoToggleState.dropInfoToggleNoticeStyle.CalcHeight(new GUIContent(dropInfoToggleState.dropInfoToggleNoticeText), width) + 12f);
            GUI.Box(new Rect((Screen.width - width) * 0.5f, 18f * scale, width, height),
                dropInfoToggleState.dropInfoToggleNoticeText, dropInfoToggleState.dropInfoToggleNoticeStyle);
        }
    }
}
