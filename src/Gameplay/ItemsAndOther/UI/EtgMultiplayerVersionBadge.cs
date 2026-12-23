// 常驻版本角标（用户需求 2026-10-27 第⑤项：没有一个地方能始终看到 Mod 版本号）。
//
// 主菜单、前厅、地牢、暂停与结算每一帧都画，位置在系统时钟正下方（时钟占右上
// `Screen.width - 126, 6, 120x20`，测试探针接管时钟时也画在同一格），不进任何开关；
// 它是 OnGUI 的最后一笔，结算页这类整屏底色不会把它盖住。
// 内容 = 插件版本 + 线协议代号 + 正在运行的 DLL 身份：
//   * 版本按 `0.<CompatibilityGen>.<DeploySeq>`，接纳兼容号取 `WireProtocol.CompatibilityRevision`；
//     内包 wire byte 独立保留255，联机前对一眼就知道两端是否兼容；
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
    internal sealed class VersionBadge
    {
        // 后台线程写、主线程读；引用赋值是原子的，volatile 保证主线程看到的是写完的字符串。
        private static volatile string versionBadgeDllTag;
        internal interface IView
        {
            bool NetworkMenuVisible { get; }
            bool CoveringPanelVisible { get; }
        }

        internal float hudCornerShift { get; private set; }
        internal float Width { get; private set; }
        private GUIStyle versionBadgeStyle, versionBadgeLeftStyle;
        private string versionBadgeText, versionBadgeTextTag;
        private bool versionBadgeTextEn;

        internal const float VersionBadgeTop = HudCornerGeometry.HudClockTop + HudCornerGeometry.HudClockHeight + HudCornerGeometry.HudBadgeGap;
        internal const float VersionBadgeHeight = HudCornerGeometry.HudBadgeHeight, VersionBadgeRightMargin = 6f;

        internal void TickHudCorner()
        {
            hudCornerShift = HudCornerAvoidanceView.MeasureShift();
        }

        internal static string VersionBadgeText(string pluginVersion, int protocol, string dllTag)
        {
            string text = AppDomain.CurrentDomain.GetData("ETGM_UI_EN") != null
                ? "Co-op Mod v" + pluginVersion + " · Proto " + protocol
                : "联机 Mod v" + pluginVersion + " · 协议 " + protocol;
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
        // 上，角标盖住按钮。面板/结算/前厅集结有自己的版式时，角标改画在左下角——那块区域在
        // 游戏里只有左下角小地图与 F9 面板的下沿；面板改窄到 ScreenshotPanelMaxWidth，正是为了不压到它。
        // #365（2026-10-29 实机 960x540）：大厅整页按 min(w/1280,h/720) 缩小，1080p 以下左下角正好压着
        // 「房间号加入 / 复制房间号」按钮的下沿——大厅里角标改落到大厅版式给出的底栏空位（两侧按钮之间）。
        // 判断只看本端已存在的界面页（不新建控件）。
        private const float VersionBadgeLeftMargin = 6f;
        private const float VersionBadgeBottomMargin = 6f;
        internal const int VersionBadgeTopRight = 0, VersionBadgeBottomLeft = 1, VersionBadgeLobbySlot = 2;

        // 大厅版式每帧写入的角标空位（屏幕像素，IMGUI 坐标）；宽为 0 = 大厅版式还没给。
        internal Rect LobbySlot { get; set; }

        // 联机面板（GUI.Window，从 y=12 起）的高度上限：下沿与左下角角标上沿之间至少留 4 px。
        internal static float PanelMaxHeightAboveBadge(float screenHeight)
        {
            return screenHeight - 12f - VersionBadgeBottomMargin - VersionBadgeHeight - 4f;
        }

        internal int VersionBadgePlacement(IView view)
        {
            try
            {
                if (view.NetworkMenuVisible)
                    return LobbySlot.width > 0f ? VersionBadgeLobbySlot : VersionBadgeBottomLeft;
                return view.CoveringPanelVisible
                    ? VersionBadgeBottomLeft : VersionBadgeTopRight;
            }
            catch (Exception) { return VersionBadgeTopRight; }
        }

        internal static Rect VersionBadgeBounds(float screenWidth, float screenHeight, float width, int placement,
            Rect slot)
        {
            float bottom = screenHeight - VersionBadgeBottomMargin - VersionBadgeHeight;
            if (placement == VersionBadgeLobbySlot)
                return new Rect(Mathf.Max(slot.x, slot.x + Mathf.Round((slot.width - width) * 0.5f)), bottom,
                    width, VersionBadgeHeight);
            if (placement == VersionBadgeBottomLeft)
                return new Rect(VersionBadgeLeftMargin, bottom, width, VersionBadgeHeight);
            return new Rect(screenWidth - VersionBadgeRightMargin - width, VersionBadgeTop, width, VersionBadgeHeight);
        }

        // #389：右上角被原生 MetaCurrencyPanel 占住时，时钟与角标整体下移到它下方。
        // 只改 y，x 与宽度仍按上面的既有规则；shift 为 0 时结果与旧实现逐像素相同。
        internal static Rect VersionBadgeBoundsBelow(float screenWidth, float width, float cornerShift)
        {
            return new Rect(screenWidth - VersionBadgeRightMargin - width, VersionBadgeTop + cornerShift,
                width, VersionBadgeHeight);
        }

        // DrawVersionBadge 传入整数 Screen.width/height。实屏入口优先用原有时钟下方的右上定位；
        // 原生货币占角时，退回 float 版的底栏专属空位，非大厅页面的定位不变。
        private Rect VersionBadgeBounds(int screenWidth, int screenHeight, float width, int placement, Rect slot)
        {
            if (placement == VersionBadgeLobbySlot)
            {
                if (hudCornerShift == 0f && width + 12f <= screenWidth * LobbyMetrics.LobbyMaxRailShare)
                    return VersionBadgeBoundsBelow(screenWidth, width, 0f);
                width = Mathf.Min(width, slot.width);
            }
            return VersionBadgeBounds((float)screenWidth, screenHeight, width, placement, slot);
        }

        internal void DrawVersionBadge(IView view)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint
                || Screen.width < 160 || Screen.height < 60) return;
            string tag = versionBadgeDllTag;
            int placement = VersionBadgePlacement(view);
            bool leftCorner = placement != VersionBadgeTopRight;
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
            bool english = AppDomain.CurrentDomain.GetData("ETGM_UI_EN") != null;
            if (versionBadgeText == null || !string.Equals(tag, versionBadgeTextTag) || english != versionBadgeTextEn)
            {
                versionBadgeTextTag = tag;
                versionBadgeTextEn = english;
                versionBadgeText = VersionBadgeText(EtgMultiplayerPlugin.PluginVersion, WireProtocol.CompatibilityRevision, tag)
                    + " · wire " + WireProtocol.Revision;
                Width = Mathf.Ceil(versionBadgeStyle.CalcSize(new GUIContent(versionBadgeText)).x);
            }
            float width = Mathf.Min(Width, Screen.width - 2f * VersionBadgeRightMargin);
            Rect bounds = placement == VersionBadgeTopRight
                ? VersionBadgeBoundsBelow(Screen.width, width, hudCornerShift)
                : VersionBadgeBounds(Screen.width, Screen.height, width, placement, LobbySlot);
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
