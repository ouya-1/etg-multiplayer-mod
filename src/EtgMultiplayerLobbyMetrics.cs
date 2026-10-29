using UnityEngine;

namespace EtgMultiplayer
{
    // #365（2026-10-29 实机 960x540）：联机大厅整页按 PanelLayoutScale 缩放，可系统时钟（右上 120x20）
    // 与版本角标是固定像素的 IMGUI 叠加层，dfGUI 位图字又只跟 GUIManager 的虚拟单位走。三处纯计算
    // 集中在这里，tests/LobbyMetricsTests.cs 离线逐档核对；大厅版式代码只调用，不另写数字。
    public partial class EtgMultiplayerPlugin
    {
        // 系统时钟格的下沿（src/EtgMultiplayerClock.cs：y 6..26；用户 2026-10-06 验收的位置，不挪）。
        internal const float SystemClockCellBottom = 26f;

        // 屏幕像素 / 设计单位：PanelLayoutScale 给的是虚拟单位里的缩放，再乘「屏幕像素 / 虚拟单位」。
        internal static float LobbyScreenScale(float layoutScale, float virtualHeight, float screenHeight)
        {
            return virtualHeight > 0f ? layoutScale * screenHeight / virtualHeight : 0f;
        }

        // 位图字绝不缩小：屏幕上的字形倍率 = TextScale × 屏幕像素每虚拟单位。540p 时一个虚拟单位只有 2/3 像素，
        // 14/16 号字只剩原生字形的 0.78/0.89 倍，最近邻采样直接丢笔画（实机：「没有」缺横、「人数」缺撇）。
        // 字号只抬到屏幕 1:1 为止；倍率本来就 ≥ 1 的画面（1080p 起）逐字不变。
        internal static float LobbyTextScale(float pixels, int fontSize, float screenPixelsPerUnit)
        {
            float scale = pixels / Mathf.Max(1, fontSize);
            return screenPixelsPerUnit > 0f ? Mathf.Max(scale, 1f / screenPixelsPerUnit) : scale;
        }

        // 顶栏右侧按钮（创建房间 / 离开房间 / 返回）的设计 y。原值 22；屏幕缩放 < 30/22 时这一行伸进时钟格
        // （屏幕 y ≤ 26），整行下移到时钟格下沿 + 4 像素；顶栏 90 高、按钮 44 高，最多下移到 44（仍在栏内）。
        internal static float LobbyTopActionY(float screenScale)
        {
            if (screenScale <= 0f) return 22f;
            return Mathf.Min(44f, Mathf.Max(22f, (SystemClockCellBottom + 4f) / screenScale));
        }

        // 版本角标在大厅里的空位：底栏两侧按钮之间（左侧最宽的一组到设计 x=494，右侧主按钮从 w-324 起，
        // 两边各让 12），换算成屏幕像素。
        internal static Rect LobbyBadgeSlot(float designWidth, float designHeight, float screenScale)
        {
            const float left = 506f;
            float right = designWidth - 336f;
            return new Rect(left * screenScale, (designHeight - 86f) * screenScale,
                Mathf.Max(0f, right - left) * screenScale, 86f * screenScale);
        }
    }
}
