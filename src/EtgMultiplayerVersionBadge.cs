// 常驻版本角标（用户需求 2026-10-27 第⑤项：没有一个地方能始终看到 Mod 版本号）。
//
// 主菜单、前厅、地牢、暂停与结算每一帧都画，位置在系统时钟正下方（时钟占右上
// `Screen.width - 126, 6, 120x20`，测试探针接管时钟时也画在同一格），不进任何开关；
// 它是 OnGUI 的最后一笔，结算页这类整屏底色不会把它盖住。
// 内容 = 插件版本 + 线协议代号 + 正在运行的 DLL 身份：
//   * 版本按 `0.<WireGen>.<DeploySeq>` 规则（见 `PluginVersion`），协议号直接取 `WireProtocol.Revision`，
//     联机前对一眼就知道两端能不能互通；
//   * DLL 身份 = 已加载插件文件 SHA256 的前 8 位（大写），与项目文档里候选身份的写法一致，报 bug 时
//     直接对得上是哪一个构建。哈希在后台线程算一次，算好之前角标只显示版本与协议，不阻塞主线程。
// 文本只在 DLL 身份到达时重建一次，平时每帧零分配。

using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // 后台线程写、主线程读；引用赋值是原子的，volatile 保证主线程看到的是写完的字符串。
        private static volatile string versionBadgeDllTag;
        private GUIStyle versionBadgeStyle;
        // 左下角那一份：同样的字号，但左对齐（右侧那道黄铜边是它的收口）。
        private GUIStyle versionBadgeLeftStyle;
        private string versionBadgeText, versionBadgeTextTag;
        private float versionBadgeWidth;

        internal const float VersionBadgeTop = 28f, VersionBadgeHeight = 18f, VersionBadgeRightMargin = 6f;

        internal static string VersionBadgeText(string pluginVersion, int protocol, string dllTag)
        {
            string text = "联机 Mod v" + pluginVersion + " · 协议 " + protocol;
            return string.IsNullOrEmpty(dllTag) ? text : text + " · " + dllTag;
        }

        // 前 4 字节的大写十六进制，即 Get-FileHash 输出的前 8 个字符。
        internal static string VersionDigestTag(byte[] digest)
        {
            if (digest == null || digest.Length < 4) return null;
            return digest[0].ToString("X2") + digest[1].ToString("X2")
                + digest[2].ToString("X2") + digest[3].ToString("X2");
        }

        internal static void BeginVersionBadgeIdentity(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete))
                    using (SHA256 sha = SHA256.Create())
                        versionBadgeDllTag = VersionDigestTag(sha.ComputeHash(stream));
                }
                catch (Exception) { }
            });
        }

        // 2026-10-28 实机截图：右上角 28..46 这一段正好压在联机大厅的「返回」按钮（以及页签右侧控件）
        // 上，角标盖住按钮。本页/面板/前厅集结有自己的版式时，角标改画在左下角——那块区域在
        // 主菜单里是空的、在游戏里只有左下角小地图与 F9 面板的下沿；面板改窄到 ScreenshotPanelMaxWidth，
        // 正是为了不压到它。判断只看本端已存在的界面页（不新建、不改版式）。
        private const float VersionBadgeLeftMargin = 6f;
        private const float VersionBadgeBottomMargin = 6f;

        private bool VersionBadgeNeedsCornerClearance()
        {
            try
            {
                return (networkMenu != null && networkMenu.IsVisible)
                    || (foyerLobbyPanel != null && foyerLobbyPanel.IsVisible)
                    || panelOpen || settlementVisible;
            }
            catch (Exception) { return false; }
        }

        private void DrawVersionBadge()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint
                || Screen.width < 160 || Screen.height < 60) return;
            string tag = versionBadgeDllTag;
            bool leftCorner = VersionBadgeNeedsCornerClearance();
            if (versionBadgeStyle == null)
            {
                versionBadgeStyle = new GUIStyle(GUI.skin.label);
                versionBadgeStyle.fontSize = 11;
                versionBadgeStyle.alignment = TextAnchor.MiddleRight;
                versionBadgeStyle.padding = new RectOffset(6, 6, 0, 0);
                versionBadgeStyle.wordWrap = false;
                versionBadgeStyle.normal.textColor = Color.white;
                versionBadgeLeftStyle = new GUIStyle(versionBadgeStyle);
                versionBadgeLeftStyle.alignment = TextAnchor.MiddleLeft;
            }
            if (versionBadgeText == null || !string.Equals(tag, versionBadgeTextTag))
            {
                versionBadgeTextTag = tag;
                versionBadgeText = VersionBadgeText(PluginVersion, WireProtocol.Revision, tag);
                versionBadgeWidth = Mathf.Ceil(versionBadgeStyle.CalcSize(new GUIContent(versionBadgeText)).x);
            }
            float width = Mathf.Min(versionBadgeWidth, Screen.width - 2f * VersionBadgeRightMargin);
            Rect bounds;
            if (leftCorner)
                bounds = new Rect(VersionBadgeLeftMargin, Screen.height - VersionBadgeBottomMargin - VersionBadgeHeight,
                    width, VersionBadgeHeight);
            else
                bounds = new Rect(Screen.width - VersionBadgeRightMargin - width, VersionBadgeTop,
                    width, VersionBadgeHeight);
            Matrix4x4 matrix = GUI.matrix;
            Color color = GUI.color, content = GUI.contentColor;
            int depth = GUI.depth;
            try
            {
                GUI.matrix = Matrix4x4.identity;
                GUI.depth = -10000;
                // 统一主题（src/EtgMultiplayerUiTheme.cs）：暗紫底 + 左侧一道黄铜边 + 奶白字。
                GUI.color = UiTheme.WithAlpha(UiTheme.Surface, 0.86f);
                GUI.DrawTexture(bounds, Texture2D.whiteTexture);
                GUI.color = UiTheme.Brass;
                GUI.DrawTexture(new Rect(bounds.x, bounds.y, 2f, bounds.height), Texture2D.whiteTexture);
                GUI.color = UiTheme.Brass;
                GUI.DrawTexture(new Rect(bounds.x + bounds.width - 2f, bounds.y, 2f, bounds.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.contentColor = UiTheme.WithAlpha(UiTheme.Ink, 0.9f);
                GUI.Label(bounds, versionBadgeText, leftCorner ? versionBadgeLeftStyle : versionBadgeStyle);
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
