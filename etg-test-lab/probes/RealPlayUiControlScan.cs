// #389 [界面] 前厅与暂停页右上角来源不明的白色碎块（2026-10-30）
//
// 票面「下一步」第 1 条：在夹具的前厅和暂停阶段枚举可见的 dfGUI 控件，记录名称、屏幕矩形、
// localScale、IsVisible、所属 GUIManager，找出与右上区域相交的。
//
// 本文件只**观测**：不启用/禁用任何控件，不改 Mod 或原生 UI 状态。输出一行一个候选（UI-SCAN-*），
// 把「谁在右上角画了东西」变成可核对的读数，而不是靠肉眼看截图猜。
//
// 第一版（native-389b）用 `dfGUIManager.WorldPointToGUI` 取矩形，再和 1920x1080 的**截图像素**区域比，
// 结果永远是 hits=0：该函数返回的是 dfGUI 的**虚拟 GUI 空间**（1920x1080 窗口里 virtual=1440x810，
// 见同轮 `UINET-CAPTURE stage=lobby-*` 的 ui=1.333 virtual=1440x810），而且 y 还按固定高度翻转过一次，
// 两种坐标混比不可能相交。现在改为直接用相机把控件四角投到**屏幕像素**（`WorldToScreenPoint` 正是
// `WorldPointToGUI` 内部的中间量，decompiled/dfGUIManager.cs:614-618），换算顺序与截图坐标一致：
// 截图 x 向右、y 自上而下。这样读数能和票面的裁图坐标（x 1784..1856、y 12..87）逐像素对照。
//
// 启用条件：环境变量 ETGM_PROBE_UI_SCAN=1。默认惰性，不影响其它轮次。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static bool UiScanRequested
    {
        get { return Environment.GetEnvironmentVariable("ETGM_PROBE_UI_SCAN") == "1"; }
    }

    // 票面给出的观察区域按 1920x1080 截图给出，这里按当前截图等比缩放。
    private const float UiScanRefWidth = 1920f;
    private const float UiScanRefHeight = 1080f;
    private const float UiScanRefLeft = 1500f;  // 票面 x>=1784，先放宽再看交集
    private const float UiScanRefTopTop = 12f;   // 票面「自上而下」y = 12..87
    private const float UiScanRefTopBottom = 87f;
    private const int UiScanMaxLines = 900;

    private static string UiF(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
    private static string UiF2(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

    // 屏幕像素里的矩形，**y 自上而下**，与截图像素同一套坐标。
    private struct UiBox
    {
        public float left, top, right, bottom;
        public bool valid;
        public float Width { get { return right - left; } }
        public float Height { get { return bottom - top; } }
    }

    // 控件四角先取 `dfControl.GetCorners()`（世界坐标，decompiled/dfControl.cs:2163），再用渲染它的相机
    // 投到屏幕；相机像素与 Screen 像素不一致时按比例换算（`ScreenToGui` 里也是这么缩的）。
    // 任一角取不到就判无效——不猜一个矩形出来。
    private static UiBox UiScanBox(dfControl control, Camera camera)
    {
        UiBox box = new UiBox();
        if (control == null || camera == null) return box;
        try
        {
            Vector3[] corners = control.GetCorners();
            if (corners == null || corners.Length == 0) return box;
            float scaleX = camera.pixelWidth > 0 ? (float)Screen.width / camera.pixelWidth : 1f;
            float scaleY = camera.pixelHeight > 0 ? (float)Screen.height / camera.pixelHeight : 1f;
            bool first = true;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 p = camera.WorldToScreenPoint(corners[i]);
                if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.x) || float.IsInfinity(p.y))
                    return box;
                float x = p.x * scaleX;
                float top = Screen.height - p.y * scaleY;
                if (first)
                {
                    box.left = box.right = x;
                    box.top = box.bottom = top;
                    first = false;
                }
                else
                {
                    if (x < box.left) box.left = x;
                    if (x > box.right) box.right = x;
                    if (top < box.top) box.top = top;
                    if (top > box.bottom) box.bottom = top;
                }
            }
            box.valid = true;
        }
        catch (Exception) { box.valid = false; }
        return box;
    }

    private static Camera UiScanCamera(dfControl control)
    {
        try
        {
            dfGUIManager manager = control.GetManager();
            Camera camera = manager != null && manager.RenderCamera != null ? manager.RenderCamera : null;
            return camera != null ? camera : Camera.main;
        }
        catch (Exception) { return Camera.main; }
    }

    private static void UiScanLine(StringBuilder text, ref int lines, string kind, dfControl control, UiBox box, string extra)
    {
        if (control == null || lines >= UiScanMaxLines) return;
        lines++;
        bool visible = false;
        try { visible = control.IsVisible; } catch (Exception) { visible = false; }
        float sx = -1f, sy = -1f;
        try { sx = control.transform.localScale.x; sy = control.transform.localScale.y; }
        catch (Exception) { sx = sy = -1f; }
        string managerName = "none";
        try
        {
            dfGUIManager manager = control.GetManager();
            if (manager != null) managerName = manager.name;
        }
        catch (Exception) { managerName = "err"; }
        text.Append("UI-SCAN-").Append(kind)
            .Append(" name=").Append(control.name)
            .Append(" type=").Append(control.GetType().Name)
            .Append(" rect=");
        if (box.valid)
            text.Append(UiF(box.left)).Append(',').Append(UiF(box.top)).Append(',')
                .Append(UiF(box.Width)).Append('x').Append(UiF(box.Height));
        else text.Append("invalid");
        text.Append(" scale=").Append(UiF2(sx)).Append('x').Append(UiF2(sy))
            .Append(" visible=").Append(visible ? 1 : 0)
            .Append(" manager=").Append(managerName);
        // `IsVisible` 只看 visible 位与父链（dfControl.cs:641），**不看透明度**：a=0 的控件也能被列出来。
        // 票面要的是「谁在右上角画了东西」，所以把不透明度与内容一并记下，零透明的行可以据此排除。
        float opacity = -1f;
        try { opacity = control.Opacity; } catch (Exception) { opacity = -1f; }
        text.Append(" opacity=").Append(UiF2(opacity));
        dfSprite sprite = control as dfSprite;
        if (sprite != null)
        {
            string spriteName = "?";
            try { spriteName = sprite.SpriteName; } catch (Exception) { spriteName = "err"; }
            text.Append(" sprite=").Append(spriteName);
        }
        dfLabel label = control as dfLabel;
        if (label != null)
        {
            string body = "?";
            try { body = label.Text; } catch (Exception) { body = "err"; }
            if (body != null && body.Length > 48) body = body.Substring(0, 48) + "..";
            text.Append(" text=").Append((body ?? "").Replace(' ', '_'));
        }
        // 祖先链（上溯到 GUIManager 为止）：判断「这个控件属于哪套面板」，比只看名字可靠。
        try
        {
            List<string> chain = new List<string>();
            Transform up = control.transform.parent;
            for (int i = 0; up != null && i < 6; i++)
            {
                chain.Add(up.name);
                if (up.GetComponent<dfGUIManager>() != null) break;
                up = up.parent;
            }
            if (chain.Count > 0) text.Append(" parent=").Append(string.Join("/", chain.ToArray()));
        }
        catch (Exception) { }
        if (!string.IsNullOrEmpty(extra)) text.Append(' ').Append(extra);
        text.Append('\n');
    }

    private static string UiScanReport(string phase)
    {
        StringBuilder text = new StringBuilder();
        text.Append("UI-SCAN phase=").Append(phase)
            .Append(" screen=").Append(Screen.width).Append('x').Append(Screen.height).Append('\n');
        dfControl[] all;
        try { all = UnityEngine.Object.FindObjectsOfType<dfControl>(); }
        catch (Exception e)
        {
            text.Append("UI-SCAN-ERROR find=").Append(e.GetType().Name).Append('\n');
            return text.ToString();
        }
        if (all == null) all = new dfControl[0];
        float scaleX = Screen.width / UiScanRefWidth;
        float scaleY = Screen.height / UiScanRefHeight;
        float zoneLeft = UiScanRefLeft * scaleX;
        float zoneRight = UiScanRefWidth * scaleX;
        float zoneTop = UiScanRefTopTop * scaleY;       // 两样都是「自上而下」，不用翻转
        float zoneBottom = UiScanRefTopBottom * scaleY;
        int lines = 0, visibleCount = 0, hits = 0, dumped = 0, noCamera = 0;
        for (int i = 0; i < all.Length && lines < UiScanMaxLines; i++)
        {
            dfControl control = all[i];
            if (control == null) continue;
            bool visible = false;
            try { visible = control.IsVisible; } catch (Exception) { visible = false; }
            if (!visible) continue;
            visibleCount++;
            Camera camera = UiScanCamera(control);
            if (camera == null) { noCamera++; continue; }
            UiBox box = UiScanBox(control, camera);
            if (!box.valid) continue;
            dumped++;
            // 全量可见控件清单：即使右上角一个都不相交，也能从这份读数里看出「谁画到了那里」。
            bool overlap = box.right > zoneLeft && box.left < zoneRight
                && box.bottom > zoneTop && box.top < zoneBottom;
            string extra = "gi=" + i + (overlap ? " HIT=1" : "")
                + ((box.Width >= UiScanRefWidth || box.Height >= UiScanRefHeight) ? " suspect=1" : "")
                + " z=" + UiF2(control.transform.position.z);
            if (overlap)
            {
                hits++;
                extra += " overlap="
                    + UiF(Mathf.Min(box.right, zoneRight) - Mathf.Max(box.left, zoneLeft)) + "x"
                    + UiF(Mathf.Min(box.bottom, zoneBottom) - Mathf.Max(box.top, zoneTop));
            }
            UiScanLine(text, ref lines, "VISIBLE", control, box, extra);
        }
        text.Append("UI-SCAN summary phase=").Append(phase)
            .Append(" total=").Append(all.Length)
            .Append(" visible=").Append(visibleCount)
            .Append(" dumped=").Append(dumped)
            .Append(" noCamera=").Append(noCamera)
            .Append(" hits=").Append(hits)
            .Append(" zone=").Append(UiF(zoneLeft)).Append(',').Append(UiF(zoneTop)).Append(',')
            .Append(UiF(zoneRight - zoneLeft)).Append('x').Append(UiF(zoneBottom - zoneTop)).Append('\n');
        return text.ToString();
    }

    private void UiScanWrite(string phase)
    {
        if (!UiScanRequested) return;
        string report;
        try { report = UiScanReport(phase); }
        catch (Exception e)
        {
            report = "UI-SCAN-ERROR phase=" + phase + " " + e.GetType().Name + ":" + e.Message + "\n";
        }
        foreach (string line in report.Split('\n'))
            if (line.Length > 0) Log(line);
    }

    // 票面「下一步」第 1 条的第二半：**关掉**候选再拍一张。只读枚举能给出「谁和这块区域相交」，
    // 但相交不等于「就是它画的」；把它隐藏一帧、另拍一张，碎块消失才算定案。拍完原样恢复可见性。
    // 启用条件：环境变量 ETGM_PROBE_UI_HIDE=<控件名>，逗号分隔，按名字精确匹配（不按类型）。
    private static string[] UiHideNames
    {
        get
        {
            string raw = Environment.GetEnvironmentVariable("ETGM_PROBE_UI_HIDE");
            if (string.IsNullOrEmpty(raw)) return new string[0];
            string[] parts = raw.Split(',');
            List<string> names = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                string name = parts[i].Trim();
                if (name.Length > 0) names.Add(name);
            }
            return names.ToArray();
        }
    }

    // 返回被隐藏的控件，调用方拍完必须把它们原样交回来。
    private static List<dfControl> UiHideRequested()
    {
        List<dfControl> hidden = new List<dfControl>();
        string[] names = UiHideNames;
        if (names.Length == 0) return hidden;
        dfControl[] all;
        try { all = UnityEngine.Object.FindObjectsOfType<dfControl>(); }
        catch (Exception) { return hidden; }
        for (int i = 0; i < all.Length && hidden.Count < names.Length; i++)
        {
            dfControl control = all[i];
            if (control == null) continue;
            bool wanted = false;
            for (int n = 0; n < names.Length; n++)
                if (control.name == names[n]) { wanted = true; break; }
            if (!wanted) continue;
            try
            {
                if (!control.IsVisible) continue;
                control.IsVisible = false;
                hidden.Add(control);
            }
            catch (Exception) { }
        }
        return hidden;
    }

    private static void UiHideRestore(List<dfControl> hidden)
    {
        if (hidden == null) return;
        for (int i = 0; i < hidden.Count; i++)
        {
            try { if (hidden[i] != null) hidden[i].IsVisible = true; } catch (Exception) { }
        }
        hidden.Clear();
    }

    private static string UiHideNameList(List<dfControl> hidden)
    {
        if (hidden == null || hidden.Count == 0) return "-";
        List<string> names = new List<string>();
        for (int i = 0; i < hidden.Count; i++)
            if (hidden[i] != null) names.Add(hidden[i].name);
        return string.Join("+", names.ToArray());
    }
}
