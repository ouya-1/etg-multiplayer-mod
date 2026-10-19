using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace EtgMultiplayer
{
    // =====================================================================================
    //  #19 上传端（mod 侧）：
    //    R1   ESC 暂停菜单里一行原生风格的可点击条目（键鼠 + 手柄，接入 df 上下导航链）。
    //    D8   显示**步骤状态**（采集 / 压缩 / 上传 / 完成），不做百分比条。
    //    R2   只采集**本进程自己的**日志 `etgm_logs/etgm_pid<pid>.log`，只要本次会话；
    //         排除 `frame-series-*.csv` 与 `udp-ready-*.txt`（本实现根本不打开它们）。
    //         可定位时按当前 `Wire session` 标签**尾部对齐**，定位不到才是整文件。
    //    R3   各端各自独立上传，无协调、无队友弹窗（这里没有任何广播代码）。
    //    R4   上传文件名内嵌会话 tag：`etgm-diag-<8hex>-<host|client>.gz`。
    //    R5   gzip；硬上限 31,457,280 字节（30 MiB，与维护者取回端同值）。超限就**尾部截断**
    //         降级，并把截断这件事明确写给玩家看——绝不静默失败。
    //    R6   ID 形如 `<角色><协议号>-<会话tag>-<message_id>`，协议号**运行时**读
    //         `WireProtocol.Revision`，绝不写死；该 ID 可复制（写系统剪贴板）。
    //    D9   ID 不落盘，只活在暂停菜单这一行里。
    //
    //  载荷 = 维护者侧 `tools/fetch_diagnostic_log.ps1` 实际校验的候选 `etgm-diagnostic/1`：
    //  单成员、FLG=0 的 gzip UTF-8 JSON，顶层恰好 schema/role/protocol/tag/scope/range/log/
    //  log_bytes/log_sha256（`tools/diagnostic_log_core.ps1` 的 Assert-DiagnosticKeys）。
    //  上传通道 = 飞书开放平台：App-A 换 tenant_access_token → `im/v1/files` 拿 file_key →
    //  `im/v1/messages` 在群里发一条 msg_type=file 的消息 → 拿到的 message_id 就是 ID 末段。
    //  取回端会按 chat_id `oc_c10b0234f4f88a256819b86c9ee3cb29` 与 sender `cli_aa462ed5e2381cc1`
    //  校验来源，所以这两个默认值与取回端保持一致；App-A 的 Secret **不写进仓库**，
    //  留空即明确报"未配置"，由玩家在 BepInEx 配置里填。
    //
    //  允许的背景判定：**主线程只做行文本刷新**；采集/压缩/上传全在后台线程做，
    //  否则 30 MiB 的 gzip 会在暂停菜单里砸出一帧长停顿（与 #23 的帧耗时要求直接冲突）。
    // =====================================================================================
    public partial class EtgMultiplayerPlugin
    {
        // R5：与 `tools/diagnostic_log_core.ps1` 的 MaxDownloadBytes 同值。
        private const int DiagnosticUploadCapBytes = 31457280;
        // 原始日志的内存上界：只读文件末尾这一段（再大也只在后台线程里，且 range 会如实声明）。
        private const int DiagnosticRawWindowBytes = 67108864;
        private const int DiagnosticHttpTimeoutMs = 30000;
        private const string DiagnosticSchema = "etgm-diagnostic/1";
        private const string DiagnosticScope = "current-session";
        private const string DiagnosticRangeBasis = "explicit-boundary";

        private enum DiagnosticUploadState { Idle, Collecting, Compressing, Uploading, Done, Failed }

        private readonly object diagnosticLock = new object();
        private DiagnosticUploadState diagnosticState = DiagnosticUploadState.Idle;
        private string diagnosticMessage = "";
        private string diagnosticUploadId = "";
        private string diagnosticDetail = "";
        private float diagnosticCopiedUntil = -1f;
        private bool diagnosticIdCopied;
        private Thread diagnosticWorker;
        private PauseMenuController diagnosticRowOwner;
        private dfButton diagnosticRow;
        private dfButton diagnosticRowAnchor;
        private dfControl diagnosticRowAnchorDown;
        private bool diagnosticRowLinked;
        private float diagnosticRowRetryAt = -1f;
        private int diagnosticRowNativeMask = -1;
        private readonly List<dfButton> diagnosticRowScan = new List<dfButton>();

        // R1（5277）：标题主菜单（Foyer.DoMainMenu 的标题画面）不显示 PauseMenuPanel，
        // 暂停菜单那行在这里点不到；所以同一行上传控件还要挂到原生标题按钮栈顶上，
        // 键鼠/手柄同样走 df 的 UIKeyControls 上下导航链。
        private MainMenuFoyerController diagnosticTitleRowOwner;
        private dfButton diagnosticTitleRow;
        private dfButton diagnosticTitleRowAnchor;
        private dfControl diagnosticTitleRowAnchorDown;
        private bool diagnosticTitleRowLinked;
        private float diagnosticTitleRowRetryAt = -1f;
        private int diagnosticTitleRowNativeMask = -1;
        private readonly List<dfButton> diagnosticTitleRowScan = new List<dfButton>();

        private bool diagnosticConfigBound;
        private ConfigEntry<string> cfgDiagEndpoint, cfgDiagAppId, cfgDiagAppSecret, cfgDiagChatId;

        private void EnsureDiagnosticConfig()
        {
            if (diagnosticConfigBound) return;
            diagnosticConfigBound = true;
            cfgDiagEndpoint = Config.Bind("Diagnostic", "Endpoint", "https://open.feishu.cn/open-apis",
                "#19 上传端 base URL（飞书开放平台）。默认与维护者取回脚本同一平台。");
            cfgDiagAppId = Config.Bind("Diagnostic", "AppId", "cli_aa462ed5e2381cc1",
                "#19 App-A 的 app_id；取回端核心按该 sender 校验消息来源，改动会让维护者拒收。");
            cfgDiagAppSecret = Config.Bind("Diagnostic", "AppSecret", "",
                "#19 App-A 的 app_secret。仓库与发行包都不带凭据：留空时这一行只报"
                + "“未配置上传凭据”，不会静默失败，也不会发任何请求。");
            cfgDiagChatId = Config.Bind("Diagnostic", "ChatId", "oc_c10b0234f4f88a256819b86c9ee3cb29",
                "#19 上传目标群 chat_id；取回端核心按该 chat_id 校验。");
        }

        // ------------------------------------------------------------------ R1：暂停菜单一行
        private void TickDiagnosticLogRow(PauseMenuController menu)
        {
            if (menu == null || menu.ExitToMainMenuButton == null) return;
            if (diagnosticRowOwner != menu)
            {
                ResetDiagnosticLogRow();
                diagnosticRowOwner = menu;
            }
            if (diagnosticRow == null && Time.unscaledTime >= diagnosticRowRetryAt) TryBuildDiagnosticLogRow(menu);
            if (diagnosticRow == null) return;
            if (diagnosticRowNativeMask != NativePauseRowMask(menu))
            {
                // 原生行集合变了（法语双高重排、QuickRestart/ExitToMainMenu 被移除…）：
                // 本行必须跟着重排并重连导航，否则会浮到别人身上、或在链上悬空。
                if (!RelayoutDiagnosticLogRow(menu)) { ResetDiagnosticLogRow(); return; }
            }
            RefreshDiagnosticLogRow();
        }

        private void ResetDiagnosticLogRow()
        {
            if (diagnosticRow != null)
            {
                try
                {
                    LinkDiagnosticLogRow(false);
                    // 与 `EtgMultiplayerKeyOptions` 同一套路：先从父面板摘掉再 Destroy，
                    // 否则销毁队列里的控件仍会被 df 布局算进去。
                    dfControl control = diagnosticRow;
                    if (control.Parent != null) control.Parent.RemoveControl(control);
                    control.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(control.gameObject);
                }
                catch (Exception) { }
            }
            diagnosticRow = null;
            diagnosticRowAnchor = null;
            diagnosticRowAnchorDown = null;
            diagnosticRowLinked = false;
            diagnosticRowNativeMask = -1;
            // 失败后不每帧重试（会刷日志），退到 2 秒后再试——df 层次未激活时 AddControl 会抛。
            diagnosticRowRetryAt = Time.unscaledTime + 2f;
        }

        private static int NativePauseRowMask(PauseMenuController menu)
        {
            int mask = 0;
            dfButton[] all = new dfButton[] { menu.ReturnToGameButton, menu.BestiaryButton,
                menu.OptionsButton, menu.QuickRestartButton, menu.ExitToMainMenuButton, menu.QuitGameButton };
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].IsVisible) mask |= 1 << i;
            return mask;
        }

        private void TryBuildDiagnosticLogRow(PauseMenuController menu)
        {
            try
            {
                dfPanel panel = menu.GetComponent<dfPanel>();
                if (panel == null || panel.gameObject == null || !panel.gameObject.activeInHierarchy) return;
                dfButton lowest = LowestNativePauseRow(menu);
                if (lowest == null) return;
                dfButton source = menu.ExitToMainMenuButton;
                dfButton font = FirstFontedPauseRow(menu, source);
                if (source == null || font == null || font.Font == null) return;

                dfButton row = panel.AddControl<dfButton>();
                row.name = "EtgmDiagnosticUploadRow";
                row.Font = font.Font;
                row.Atlas = source.Atlas;
                row.TextScale = ApplyNetworkMenuTextScale(source.TextScale);
                row.TextScaleMode = source.TextScaleMode;
                row.TextColor = source.TextColor;
                row.FocusTextColor = source.FocusTextColor;
                row.HoverTextColor = source.HoverTextColor;
                row.PressedTextColor = source.PressedTextColor;
                row.DisabledTextColor = source.DisabledTextColor;
                row.Shadow = source.Shadow;
                row.ShadowColor = source.ShadowColor;
                row.ShadowOffset = source.ShadowOffset;
                row.Padding = new RectOffset(source.Padding.left, source.Padding.right,
                    source.Padding.top, source.Padding.bottom);
                row.AutoSize = false;
                row.Pivot = source.Pivot;
                row.TextAlignment = source.TextAlignment;
                row.VerticalAlignment = source.VerticalAlignment;
                row.Size = new Vector2(source.Size.x, source.Size.y);
                row.IsVisible = true;
                row.IsInteractive = true;
                row.CanFocus = true;
                row.Click += delegate { OnDiagnosticLogRowClicked(); };
                row.GotFocus += delegate
                {
                    AkSoundEngine.PostEvent("Play_UI_menu_select_01", menu.gameObject);
                };
                SetLayerRecursive(row, source.gameObject.layer);
                // 本行落在原生最后一行**下面**，也就是暂停面板原有的内容范围之外。
                // 面板若开着裁剪就会被整行切掉（菜单侧同一个坑：`networkMenu.ClipChildren = false`），
                // 所以这里明确关掉裁剪——只改这一个开关，不重排、不缩放原生控件。
                panel.ClipChildren = false;
                // 原生 RevertToBaseState 会销毁并清空这个列表；把本行挂上去，
                // 原生清理就不会留下孤儿控件（下一帧 tick 会按需重建）。
                if (menu.AdditionalMenuElementsToClear != null
                    && !menu.AdditionalMenuElementsToClear.Contains(row.gameObject))
                    menu.AdditionalMenuElementsToClear.Add(row.gameObject);
                diagnosticRow = row;
                if (!RelayoutDiagnosticLogRow(menu))
                {
                    ResetDiagnosticLogRow();
                    return;
                }
                LogBoth("Diagnostic upload row installed in the native pause menu.");
            }
            catch (Exception e)
            {
                ResetDiagnosticLogRow();
                LogBoth("Diagnostic upload row failed: " + e.Message);
            }
        }

        // dfGUI 的面板坐标 y **向下**增大（原生 `RemoveQuitButtonAndRealignVertically` 依次
        // +9/+12/+15/+21/+24 把整栈下移填补被删掉的最后一行；`OnVisibilityChanged` 的法语双高
        // 分支则给上面两行 -(18) 挤空间）。所以"最下面一行"是 y **最大**的那一行，
        // 本行挂在它下面 = y 更大 = 加一个行距。
        private dfButton LowestNativePauseRow(PauseMenuController menu)
        {
            diagnosticRowScan.Clear();
            dfButton[] all = new dfButton[] { menu.ReturnToGameButton, menu.BestiaryButton,
                menu.OptionsButton, menu.QuickRestartButton, menu.ExitToMainMenuButton, menu.QuitGameButton };
            foreach (dfButton button in all)
                if (button != null && button.IsVisible) diagnosticRowScan.Add(button);
            if (diagnosticRowScan.Count == 0) return null;
            diagnosticRowScan.Sort(delegate(dfButton a, dfButton b)
            {
                return b.RelativePosition.y.CompareTo(a.RelativePosition.y);
            });
            return diagnosticRowScan[0];
        }

        private static dfButton FirstFontedPauseRow(PauseMenuController menu, dfButton fallback)
        {
            dfButton[] all = new dfButton[] { menu.ReturnToGameButton, menu.BestiaryButton,
                menu.OptionsButton, menu.QuickRestartButton, menu.ExitToMainMenuButton, menu.QuitGameButton };
            foreach (dfButton button in all)
                if (button != null && button.Font != null) return button;
            return fallback != null && fallback.Font != null ? fallback : null;
        }

        // 行位与导航链要一起重算：原生会因为法语双高或删除行而整体平移，
        // 锚点换了却只改 y 的话，上下键就会把焦点交给一个已经不在那一行附近的老锚点。
        private bool RelayoutDiagnosticLogRow(PauseMenuController menu)
        {
            if (diagnosticRow == null) return false;
            dfButton lowest = LowestNativePauseRow(menu);
            if (lowest == null) return false;
            // 行距取原生行之间的最小正间距（简中/英文下就是 51），写死会跟原生错位。
            float pitch = 51f;
            for (int i = 1; i < diagnosticRowScan.Count; i++)
            {
                float gap = Mathf.Abs(diagnosticRowScan[i].RelativePosition.y
                    - diagnosticRowScan[i - 1].RelativePosition.y);
                if (gap > 20f && gap < pitch) pitch = gap;
            }
            bool anchorChanged = lowest != diagnosticRowAnchor;
            if (anchorChanged)
            {
                LinkDiagnosticLogRow(false);
                diagnosticRowAnchor = lowest;
                diagnosticRowAnchorDown = null;
                if (!LinkDiagnosticLogRow(true)) return false;
            }
            diagnosticRow.RelativePosition = new Vector3(lowest.RelativePosition.x,
                lowest.RelativePosition.y + pitch, lowest.RelativePosition.z);
            diagnosticRowNativeMask = NativePauseRowMask(menu);
            return true;
        }

        // 禁用（上传中）时把所有导航指针绕过本行——直接留一个 IsEnabled=false 的行在链上，
        // dfGUI 的 Focus() 不会把焦点交给它，玩家会卡在最下面那一行下不去也回不来。
        // 这正是原生对禁用条目做的事（见 TickPauseMenuLabel 里"skipped in navigation"的注释）。
        private bool LinkDiagnosticLogRow(bool linked)
        {
            if (diagnosticRow == null || diagnosticRowAnchor == null) return false;
            if (linked == diagnosticRowLinked) return true;
            UIKeyControls anchorKeys = diagnosticRowAnchor.GetComponent<UIKeyControls>();
            if (anchorKeys == null) return false;
            UIKeyControls rowKeys = diagnosticRow.GetComponent<UIKeyControls>();
            if (rowKeys == null) rowKeys = diagnosticRow.gameObject.AddComponent<UIKeyControls>();
            if (linked)
            {
                diagnosticRowAnchorDown = anchorKeys.down;
                rowKeys.up = diagnosticRowAnchor;
                rowKeys.down = diagnosticRowAnchorDown != null ? diagnosticRowAnchorDown : diagnosticRowAnchor;
                rowKeys.left = rowKeys.right = null;
                rowKeys.selectOnAction = true;
                anchorKeys.down = diagnosticRow;
                UIKeyControls below = rowKeys.down.GetComponent<UIKeyControls>();
                if (below != null) below.up = diagnosticRow;
            }
            else
            {
                anchorKeys.down = diagnosticRowAnchorDown;
                if (diagnosticRowAnchorDown != null)
                {
                    UIKeyControls below = diagnosticRowAnchorDown.GetComponent<UIKeyControls>();
                    if (below != null) below.up = diagnosticRowAnchor;
                }
                rowKeys.up = null;
                rowKeys.down = null;
            }
            diagnosticRowLinked = linked;
            return true;
        }

        // D8：只报步骤，不报百分比。R5：截断要在文案里说出来。R6：ID 可复制。
        private void SnapshotDiagnosticRowState(out DiagnosticUploadState state, out string message,
            out string id, out string detail)
        {
            lock (diagnosticLock)
            {
                state = diagnosticState;
                message = diagnosticMessage;
                id = diagnosticUploadId;
                detail = diagnosticDetail;
            }
        }

        private static bool DiagnosticStateBusy(DiagnosticUploadState state)
        {
            return state == DiagnosticUploadState.Collecting || state == DiagnosticUploadState.Compressing
                || state == DiagnosticUploadState.Uploading;
        }

        private string DiagnosticRowText()
        {
            DiagnosticUploadState state;
            string message, id, detail;
            SnapshotDiagnosticRowState(out state, out message, out id, out detail);
            EnsureDiagnosticConfig();
            bool configured = cfgDiagAppSecret != null && !string.IsNullOrEmpty(cfgDiagAppSecret.Value);
            // R6：ID 只活在界面里（D9），出现即写系统剪贴板，免得玩家手抄 40 位字符串。
            if (state == DiagnosticUploadState.Done && !diagnosticIdCopied && !string.IsNullOrEmpty(id))
            {
                diagnosticIdCopied = true;
                diagnosticCopiedUntil = Time.unscaledTime + 4f;
                if (!ClipboardBridge.SetText(id)) { diagnosticCopiedUntil = -1f; LogBoth("Diagnostic ID clipboard write failed."); }
            }
            string text;
            if (state == DiagnosticUploadState.Done && !string.IsNullOrEmpty(id)
                && Time.unscaledTime < diagnosticCopiedUntil)
                text = MenuText("Diagnostic ID copied to clipboard: ", "诊断日志 ID 已复制到剪贴板：") + id;
            else if (state == DiagnosticUploadState.Done && !string.IsNullOrEmpty(id))
                text = MenuText("Diagnostic ID ", "诊断日志 ID ") + id
                    + MenuText(" (click to copy)", "（点击复制）");
            else if (state == DiagnosticUploadState.Collecting)
                text = MenuText("Diagnostic log: collecting (1/4)", "诊断日志：正在采集（1/4）");
            else if (state == DiagnosticUploadState.Compressing)
                text = MenuText("Diagnostic log: compressing (2/4)", "诊断日志：正在压缩（2/4）");
            else if (state == DiagnosticUploadState.Uploading)
                text = MenuText("Diagnostic log: uploading (3/4)", "诊断日志：正在上传（3/4）");
            else if (state == DiagnosticUploadState.Failed)
                text = MenuText("Diagnostic log upload failed: ", "诊断日志上传失败：")
                    + (string.IsNullOrEmpty(message) ? MenuText("unknown", "原因未知") : message)
                    + MenuText(" (click to retry)", "（点击重试）");
            else
                text = configured
                    ? MenuText("Upload diagnostic log", "上传诊断日志")
                    : MenuText("Upload diagnostic log (upload credentials not configured)",
                        "上传诊断日志（未配置上传凭据）");
            // 完成态那一行必须把 R5 的**截断降级**或保留范围说出来，不能让玩家以为拿到的是全文。
            if (state == DiagnosticUploadState.Done && !string.IsNullOrEmpty(detail))
                text += "  [" + detail + "]";
            return text;
        }

        // R1：上传中禁用本行（步骤状态始终可见）；完成后仍可点击（复制 ID）。
        // 两张入口（暂停菜单 / 标题主菜单）共用这一份状态与文案，各自的导航链由调用方接/摘。
        private bool ApplyDiagnosticRowState(dfButton row)
        {
            if (row == null) return false;
            DiagnosticUploadState state;
            string message, id, detail;
            SnapshotDiagnosticRowState(out state, out message, out id, out detail);
            bool busy = DiagnosticStateBusy(state);
            row.Text = DiagnosticRowText();
            row.IsEnabled = !busy;
            row.IsInteractive = !busy;
            return busy;
        }

        private bool DiagnosticRowBusy()
        {
            DiagnosticUploadState state;
            string message, id, detail;
            SnapshotDiagnosticRowState(out state, out message, out id, out detail);
            return DiagnosticStateBusy(state);
        }

        private void RefreshDiagnosticLogRow()
        {
            if (diagnosticRow == null) return;
            bool busy = ApplyDiagnosticRowState(diagnosticRow);
            LinkDiagnosticLogRow(!busy);
        }

        private void OnDiagnosticLogRowClicked()
        {
            DiagnosticUploadState state;
            string id;
            lock (diagnosticLock)
            {
                state = diagnosticState;
                id = diagnosticUploadId;
            }
            if (state == DiagnosticUploadState.Collecting || state == DiagnosticUploadState.Compressing
                || state == DiagnosticUploadState.Uploading) return;
            if (state == DiagnosticUploadState.Done && !string.IsNullOrEmpty(id))
            {
                // 复制失败只影响"已复制"提示，**不能**把已经拿到的 ID 从界面上抹掉：
                // 它不落盘（D9），抹掉就等于让玩家重跑一次上传。
                if (ClipboardBridge.SetText(id)) diagnosticCopiedUntil = Time.unscaledTime + 4f;
                else LogBoth("Diagnostic ID clipboard write failed on click.");
                return;
            }
            BeginDiagnosticUpload();
        }

        private void BeginDiagnosticUpload()
        {
            EnsureDiagnosticConfig();
            if (cfgDiagAppSecret == null || string.IsNullOrEmpty(cfgDiagAppSecret.Value))
            {
                SetDiagnosticStep(DiagnosticUploadState.Failed,
                    MenuText("upload credentials not configured", "未配置上传凭据"), false);
                return;
            }
            Thread existing = diagnosticWorker;
            if (existing != null && existing.IsAlive) return;
            diagnosticIdCopied = false;
            diagnosticCopiedUntil = -1f;
            SetDiagnosticStep(DiagnosticUploadState.Collecting, "", false);
            Thread worker = new Thread(DiagnosticUploadWorker);
            worker.IsBackground = true;
            worker.Name = "etgm-diagnostic-upload";
            diagnosticWorker = worker;
            worker.Start();
        }

        private void SetDiagnosticStep(DiagnosticUploadState state, string message, bool keepId)
        {
            lock (diagnosticLock)
            {
                diagnosticState = state;
                if (!string.IsNullOrEmpty(message)) diagnosticMessage = message;
                else if (state == DiagnosticUploadState.Collecting || state == DiagnosticUploadState.Compressing
                    || state == DiagnosticUploadState.Uploading) diagnosticMessage = "";
                if (!keepId) diagnosticUploadId = "";
            }
        }

        private void SetDiagnosticDone(string id, string detail)
        {
            lock (diagnosticLock)
            {
                diagnosticState = DiagnosticUploadState.Done;
                diagnosticUploadId = id;
                diagnosticDetail = detail;
                diagnosticMessage = detail;
            }
        }

        // ------------------------------------------------------------------ R1：标题主菜单一行
        // 标题画面（Foyer.DoMainMenu）不显示 PauseMenuPanel，暂停菜单那行在这里点不到；
        // 5277 要求主菜单/前厅都能点，所以同一套上传控件还要挂在 MainMenuFoyerController
        // 原生按钮栈的最上面一行，键鼠/手柄同样走 df 的 UIKeyControls 上下导航链。
        private void TickDiagnosticTitleRow(MainMenuFoyerController menu)
        {
            if (menu == null || menu.QuitGameButton == null) return;
            if (diagnosticTitleRowOwner != menu)
            {
                ResetDiagnosticTitleRow(false);
                diagnosticTitleRowOwner = menu;
            }
            if (diagnosticTitleRow == null)
            {
                // 原生 layout 钩子还没跑过时 ConfigureNetworkMenuEntry 会建行；
                // 这里再兜一次，失败后 2 秒退避（df 层次未激活时 AddControl 会抛）。
                if (Time.unscaledTime >= diagnosticTitleRowRetryAt) ConfigureNetworkMenuEntry(menu);
                if (diagnosticTitleRow == null) return;
            }
            if (diagnosticTitleRowNativeMask != NativeTitleRowMask(menu))
            {
                // 原生行集合变了（ContinueGame 出现/消失…）：本行跟着重排并重连导航。
                if (!RelayoutDiagnosticTitleRow(menu)) { ResetDiagnosticTitleRow(true); return; }
            }
            RefreshDiagnosticTitleRow(menu);
        }

        private void ResetDiagnosticTitleRow(bool deferRetry)
        {
            if (diagnosticTitleRow != null)
            {
                try
                {
                    LinkDiagnosticTitleRow(false);
                    // 与暂停菜单行同一套路：先从父面板摘掉再 Destroy，
                    // 否则销毁队列里的控件仍会被 df 布局算进去。
                    dfControl control = diagnosticTitleRow;
                    if (control.Parent != null) control.Parent.RemoveControl(control);
                    control.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(control.gameObject);
                }
                catch (Exception) { }
            }
            diagnosticTitleRow = null;
            diagnosticTitleRowAnchor = null;
            diagnosticTitleRowAnchorDown = null;
            diagnosticTitleRowLinked = false;
            diagnosticTitleRowNativeMask = -1;
            diagnosticTitleRowOwner = null;
            diagnosticTitleRowRetryAt = deferRetry ? Time.unscaledTime + 2f : -1f;
        }

        private static dfButton[] TitleNativeRows(MainMenuFoyerController menu)
        {
            return new dfButton[] { menu.ContinueGameButton, menu.NewGameButton,
                menu.XboxLiveButton, menu.ControlsButton, menu.QuitGameButton };
        }

        private static int NativeTitleRowMask(MainMenuFoyerController menu)
        {
            int mask = 0;
            dfButton[] all = TitleNativeRows(menu);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].IsVisible) mask |= 1 << i;
            return mask;
        }

        // dfGUI 的 y **向下**增大（标题按钮沿 QuitGameButton 往上依次 -51/-102/…），
        // 所以"最上面一行"是 y 最小、且可见的那一行。
        private dfButton TopNativeTitleRow(MainMenuFoyerController menu)
        {
            diagnosticTitleRowScan.Clear();
            foreach (dfButton button in TitleNativeRows(menu))
                if (button != null && button.IsVisible) diagnosticTitleRowScan.Add(button);
            if (diagnosticTitleRowScan.Count == 0) return null;
            diagnosticTitleRowScan.Sort(delegate(dfButton a, dfButton b)
            {
                return a.RelativePosition.y.CompareTo(b.RelativePosition.y);
            });
            return diagnosticTitleRowScan[0];
        }

        private bool RelayoutDiagnosticTitleRow(MainMenuFoyerController menu)
        {
            if (diagnosticTitleRow == null) return false;
            dfButton top = TopNativeTitleRow(menu);
            if (top == null) return false;
            // 行距取原生行之间的最小正间距（简中/英文下就是 51），不写死以免跟原生错位。
            float pitch = 51f;
            for (int i = 1; i < diagnosticTitleRowScan.Count; i++)
            {
                float gap = Mathf.Abs(diagnosticTitleRowScan[i].RelativePosition.y
                    - diagnosticTitleRowScan[i - 1].RelativePosition.y);
                if (gap > 20f && gap < pitch) pitch = gap;
            }
            bool anchorChanged = top != diagnosticTitleRowAnchor;
            if (anchorChanged)
            {
                LinkDiagnosticTitleRow(false);
                diagnosticTitleRowAnchor = top;
                diagnosticTitleRowAnchorDown = null;
                if (!LinkDiagnosticTitleRow(true)) return false;
            }
            diagnosticTitleRow.RelativePosition = new Vector3(menu.QuitGameButton.RelativePosition.x,
                top.RelativePosition.y - pitch, top.RelativePosition.z);
            diagnosticTitleRowNativeMask = NativeTitleRowMask(menu);
            return true;
        }

        // 与暂停菜单行同一语义：上传中把导航指针绕过本行（dfGUI 的 Focus() 不交给禁用行，
        // 否则上下键会卡在栈顶下不去/回不来）。原生标题链是循环链：QuitGameButton.down 指第一行。
        private bool LinkDiagnosticTitleRow(bool linked)
        {
            if (diagnosticTitleRow == null || diagnosticTitleRowOwner == null) return false;
            dfButton quit = diagnosticTitleRowOwner.QuitGameButton;
            if (quit == null) return false;
            if (linked == diagnosticTitleRowLinked) return true;
            UIKeyControls quitKeys = quit.GetComponent<UIKeyControls>();
            if (quitKeys == null) return false;
            UIKeyControls rowKeys = diagnosticTitleRow.GetComponent<UIKeyControls>();
            if (rowKeys == null) rowKeys = diagnosticTitleRow.gameObject.AddComponent<UIKeyControls>();
            if (linked)
            {
                diagnosticTitleRowAnchorDown = quitKeys.down;
                rowKeys.up = quit;
                rowKeys.down = diagnosticTitleRowAnchorDown != null ? diagnosticTitleRowAnchorDown : quit;
                rowKeys.left = rowKeys.right = null;
                rowKeys.selectOnAction = true;
                quitKeys.down = diagnosticTitleRow;
                UIKeyControls below = rowKeys.down.GetComponent<UIKeyControls>();
                if (below != null) below.up = diagnosticTitleRow;
            }
            else
            {
                quitKeys.down = diagnosticTitleRowAnchorDown;
                if (diagnosticTitleRowAnchorDown != null)
                {
                    UIKeyControls below = diagnosticTitleRowAnchorDown.GetComponent<UIKeyControls>();
                    if (below != null) below.up = quit;
                }
                rowKeys.up = null;
                rowKeys.down = null;
            }
            diagnosticTitleRowLinked = linked;
            return true;
        }

        private bool EnsureDiagnosticTitleRow(MainMenuFoyerController menu)
        {
            if (menu == null || menu.NewGameButton == null || menu.QuitGameButton == null) return false;
            if (diagnosticTitleRowOwner != menu)
            {
                ResetDiagnosticTitleRow(false);
                diagnosticTitleRowOwner = menu;
            }
            if (diagnosticTitleRow != null) return true;
            if (Time.unscaledTime < diagnosticTitleRowRetryAt) return false;
            try
            {
                dfButton source = menu.NewGameButton;
                dfControl parent = source.Parent;
                if (parent == null || parent.gameObject == null || !parent.gameObject.activeInHierarchy) return false;
                dfButton row = parent.AddControl<dfButton>();
                row.name = "EtgmDiagnosticUploadTitleRow";
                row.Font = source.Font;
                row.Atlas = source.Atlas;
                row.TextScale = ApplyNetworkMenuTextScale(source.TextScale);
                row.TextScaleMode = source.TextScaleMode;
                row.TextColor = source.TextColor;
                row.FocusTextColor = source.FocusTextColor;
                row.HoverTextColor = source.HoverTextColor;
                row.PressedTextColor = source.PressedTextColor;
                row.DisabledTextColor = source.DisabledTextColor;
                row.Shadow = source.Shadow;
                row.ShadowColor = source.ShadowColor;
                row.ShadowOffset = source.ShadowOffset;
                row.Padding = new RectOffset(source.Padding.left, source.Padding.right,
                    source.Padding.top, source.Padding.bottom);
                row.AutoSize = false;
                row.Pivot = source.Pivot;
                row.TextAlignment = source.TextAlignment;
                row.VerticalAlignment = source.VerticalAlignment;
                row.Size = new Vector2(source.Size.x, source.Size.y);
                row.IsVisible = true;
                row.IsInteractive = true;
                row.CanFocus = true;
                row.Click += delegate { OnDiagnosticLogRowClicked(); };
                row.GotFocus += delegate
                {
                    AkSoundEngine.PostEvent("Play_UI_menu_select_01", menu.gameObject);
                };
                SetLayerRecursive(row, source.gameObject.layer);
                // 本行落在原生按钮栈顶上方；面板若开着裁剪会被整行切掉，与暂停菜单行同一个坑。
                dfPanel panel = parent as dfPanel;
                if (panel != null) panel.ClipChildren = false;
                diagnosticTitleRow = row;
                if (!RelayoutDiagnosticTitleRow(menu))
                {
                    ResetDiagnosticTitleRow(true);
                    return false;
                }
                ApplyDiagnosticRowState(row);
                LogBoth("Diagnostic upload row installed in the native title menu.");
                return true;
            }
            catch (Exception e)
            {
                ResetDiagnosticTitleRow(true);
                LogBoth("Diagnostic upload title row failed: " + e.Message);
                return false;
            }
        }

        // 并入 ConfigureNetworkMenuEntry 的同一条循环链：栈尾 QuitGameButton.down → 本行 → 原第一行。
        // 上传中禁用或联机面板打开时从链里摘掉（本行仍显示步骤文案）。
        private void LinkDiagnosticTitleNavigation(List<dfControl> order)
        {
            if (order == null || diagnosticTitleRow == null || DiagnosticRowBusy()) return;
            if (networkMenuView != NetworkMenuView.Closed) return;
            order.Insert(0, diagnosticTitleRow);
        }

        // SetMenuNavigation 重新写过原生链之后，同步本行的链接状态与撤销快照。
        private void MarkDiagnosticTitleNavigation(List<dfControl> order)
        {
            if (diagnosticTitleRow == null) return;
            bool included = order != null && order.Count > 0 && order[0] == diagnosticTitleRow;
            if (included)
            {
                diagnosticTitleRowLinked = true;
                diagnosticTitleRowAnchorDown = order.Count > 1 ? order[1] : null;
                return;
            }
            diagnosticTitleRowLinked = false;
            diagnosticTitleRowAnchorDown = null;
            UIKeyControls rowKeys = diagnosticTitleRow.GetComponent<UIKeyControls>();
            if (rowKeys != null)
            {
                rowKeys.up = null;
                rowKeys.down = null;
            }
        }

        private void RefreshDiagnosticTitleRow(MainMenuFoyerController menu)
        {
            if (diagnosticTitleRow == null) return;
            bool busy = ApplyDiagnosticRowState(diagnosticTitleRow);
            // 原生菜单空闲 20 秒会整体淡出（PREVENT_MAIN_MENU_TEXT 时整栈透明），
            // 本行跟着同源按钮一起淡，避免标题画面上挂着一块永远亮着的行。
            if (menu != null && menu.NewGameButton != null)
                diagnosticTitleRow.Opacity = menu.NewGameButton.Opacity;
            diagnosticTitleRow.IsVisible = networkMenuView == NetworkMenuView.Closed;
            if (!diagnosticTitleRow.IsVisible || busy) LinkDiagnosticTitleRow(false);
            else LinkDiagnosticTitleRow(true);
        }

        // 原生 DisableMainMenu 会禁用/隐藏标题按钮；本行必须一起离链并隐藏，
        // 否则它会成为链上唯一可聚焦控件，随后场景切换还会指向已失效对象。
        private void HideDiagnosticTitleRow()
        {
            LinkDiagnosticTitleRow(false);
            if (diagnosticTitleRow != null) diagnosticTitleRow.IsVisible = false;
        }

        // ------------------------------------------------------------------ 后台执行体
        private void DiagnosticUploadWorker()
        {
            try
            {
                string fileName, detail;
                bool degraded;
                byte[] payload = CollectDiagnosticPayload(out fileName, out detail, out degraded);
                SetDiagnosticStep(DiagnosticUploadState.Uploading, "", true);
                string messageId = UploadDiagnosticPayload(payload, fileName);
                string id = DiagnosticIdPrefix() + "-" + DiagnosticSessionTag() + "-" + messageId;
                SetDiagnosticDone(id, detail);
                // D9：ID **不持久化**。`LogBoth` 会把它写进 `etgm_logs/etgm_pid<pid>.log`
                // （`EtgMultiplayerMod.cs:1261` 的 `fileLog.WriteLine`），那是持久文件，
                // 所以完成行不记 ID —— ID 只走暂停菜单显示与剪贴板。
                LogBoth("Diagnostic upload complete: " + fileName + " (" + payload.Length + " bytes)"
                    + (degraded ? ", TAIL-TRUNCATED" : ""));
            }
            catch (Exception e)
            {
                // 上传失败必须明说；错误文案里不带凭据、不带响应正文。
                string reason = e == null ? "unknown" : e.Message;
                lock (diagnosticLock)
                {
                    diagnosticState = DiagnosticUploadState.Failed;
                    diagnosticMessage = reason;
                    diagnosticUploadId = "";
                }
                LogBoth("Diagnostic upload failed: " + reason);
            }
        }

        private string DiagnosticSessionTag()
        {
            if (wireSessionId == Guid.Empty) return "00000000";
            return WireSessionKey.ShortId(wireSessionId).ToLowerInvariant();
        }

        private char DiagnosticRoleLetter()
        {
            if (IsClient) return 'C';
            if (hosting) return 'H';
            return 'S';
        }

        private string DiagnosticRoleWord()
        {
            return DiagnosticRoleLetter() == 'C' ? "client" : DiagnosticRoleLetter() == 'H' ? "host" : "solo";
        }

        // R6：协议号**运行时**读 `WireProtocol.Revision`，任何写死的数字都是错的。
        private string DiagnosticIdPrefix()
        {
            int protocol = WireProtocol.Revision;
            return DiagnosticRoleLetter().ToString() + protocol.ToString(CultureInfo.InvariantCulture);
        }

        // R2 + R5：采集 → 打包 → gzip → 超限尾部截断。全部在后台线程。
        private byte[] CollectDiagnosticPayload(out string fileName, out string detail, out bool degraded)
        {
            degraded = false;
            SetDiagnosticStep(DiagnosticUploadState.Collecting, "", false);
            string path = Path.Combine(Path.Combine(Paths.PluginPath, "etgm_logs"),
                "etgm_pid" + System.Diagnostics.Process.GetCurrentProcess().Id + ".log");
            if (!File.Exists(path))
                throw new InvalidOperationException("本进程日志不存在：" + path);

            long fileLength;
            byte[] window;
            long windowStart;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            {
                fileLength = stream.Length;
                windowStart = Math.Max(0L, fileLength - DiagnosticRawWindowBytes);
                long want = fileLength - windowStart;
                stream.Seek(windowStart, SeekOrigin.Begin);
                window = new byte[(int)want];
                int read = 0;
                while (read < window.Length)
                {
                    int n = stream.Read(window, read, window.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read < window.Length) Array.Resize(ref window, read);
            }

            // 尾部对齐：定位**当前**会话标签的那一行 `Wire session <tag> ...`。
            // 它只对本进程自己的日志做，且只认当前 tag（旧 tag 的行不参与）。
            long regionStart = windowStart;
            string tag = DiagnosticSessionTag();
            if (tag != "00000000")
            {
                byte[] needle = Encoding.UTF8.GetBytes("Wire session " + tag);
                int hit = LastIndexOf(window, needle);
                if (hit >= 0)
                {
                    while (hit > 0 && window[hit - 1] != (byte)'\n') hit--;
                    regionStart = windowStart + hit;
                }
            }
            int regionOffset = (int)(regionStart - windowStart);
            byte[] region = new byte[window.Length - regionOffset];
            Buffer.BlockCopy(window, regionOffset, region, 0, region.Length);
            long originalBytes = fileLength - regionStart;

            SetDiagnosticStep(DiagnosticUploadState.Compressing, "", false);
            UTF8Encoding strict = new UTF8Encoding(false, true);
            byte[] kept = region;
            byte[] gzip = null;
            byte[] logBytes = null;
            string log = null;
            bool bomStripped = windowStart == 0 && regionStart == 0;
            for (int attempt = 0; ; attempt++)
            {
                int skip = bomStripped && kept.Length >= 3 && kept[0] == 0xEF && kept[1] == 0xBB && kept[2] == 0xBF ? 3 : 0;
                if (skip > 0)
                {
                    byte[] trimmed = new byte[kept.Length - skip];
                    Buffer.BlockCopy(kept, skip, trimmed, 0, trimmed.Length);
                    log = strict.GetString(trimmed);
                }
                else log = strict.GetString(kept);
                if (log.IndexOf('\0') >= 0) log = log.Replace('\0', ' ');
                if (!HasNonWhitespace(log)) throw new InvalidOperationException("本进程日志为空，无可上传内容。");
                logBytes = strict.GetBytes(log);
                long keepEnd = fileLength;
                long keepStart = keepEnd - logBytes.Length;
                bool truncated = originalBytes > logBytes.Length;
                byte[] json = BuildDiagnosticPackageJson(log, logBytes.Length, Sha256Hex(logBytes),
                    keepStart, keepEnd, originalBytes, truncated);
                gzip = Gzip(json);
                if (gzip.Length <= DiagnosticUploadCapBytes) break;
                degraded = true;
                if (attempt >= 24 || kept.Length <= 1)
                    throw new InvalidOperationException("日志压缩后仍超过 30 MiB，无法上传。");
                long target = (long)DiagnosticUploadCapBytes * 3L / 4L;
                int cut = kept.Length - (int)Math.Max(1L, (long)kept.Length * target / gzip.Length);
                if (cut < 1) cut = Math.Max(1, kept.Length / 8);
                cut = AlignAfterNewline(kept, cut);
                // 回退切点也必须是 UTF-8 安全边界：每行都带换行时走不到这里，
                // 但一旦走到，`kept.Length / 2` 可能落在多字节字符中间，
                // 下一轮顶部的严格解码（`new UTF8Encoding(false, true)`）会直接抛。
                if (cut <= 0 || cut >= kept.Length) cut = AlignToCodePoint(kept, kept.Length / 2);
                byte[] smaller = new byte[kept.Length - cut];
                Buffer.BlockCopy(kept, cut, smaller, 0, smaller.Length);
                kept = smaller;
                bomStripped = false;
            }

            // R4：文件名内嵌会话 tag。
            fileName = "etgm-diag-" + tag + "-" + DiagnosticRoleWord() + ".gz";
            long head = fileLength - logBytes.Length;
            detail = degraded
                ? MenuText("TAIL-TRUNCATED: ", "已按尾部截断：原 ") + originalBytes.ToString(CultureInfo.InvariantCulture)
                    + MenuText(" bytes -> kept ", " 字节 → 保留 ") + logBytes.Length.ToString(CultureInfo.InvariantCulture)
                    + MenuText(" bytes", " 字节")
                : MenuText("kept ", "保留 ") + logBytes.Length.ToString(CultureInfo.InvariantCulture)
                    + MenuText(" bytes from offset ", " 字节，起始偏移 ") + head.ToString(CultureInfo.InvariantCulture);
            LogBoth("Diagnostic package built: " + fileName + " log=" + logBytes.Length + " raw=" + originalBytes
                + " gzip=" + gzip.Length + (degraded ? " (tail-truncated)" : "") + ".");
            return gzip;
        }

        // 截断只在**行边界**上做：'\n' 不可能出现在多字节 UTF-8 序列内部，所以按它切分永远不会切碎字符。
        // 把任意字节偏移向前推到**码点边界**：UTF-8 的后续字节都在 0x80..0xBF，
        // 跳过它们就落在一个合法的起始字节上（越界则回退到 0，表示整段丢弃）。
        private static int AlignToCodePoint(byte[] data, int from)
        {
            int i = Math.Max(0, Math.Min(from, data.Length));
            while (i < data.Length && (data[i] & 0xC0) == 0x80) i++;
            return i >= data.Length ? 0 : i;
        }

        private static int AlignAfterNewline(byte[] data, int from)
        {
            int i = Math.Max(0, from);
            while (i < data.Length && data[i] != (byte)'\n') i++;
            return i < data.Length ? i + 1 : data.Length;
        }

        // 这个构建的 mscorlib 是 .NET 3.5 面：`string.IsNullOrWhiteSpace` 不存在（实测编译期 CS0117），
        // 而取回端对 log 的判据是"非空非纯空白"，所以这里自己实现同一判据。
        private static bool HasNonWhitespace(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < value.Length; i++)
                if (!char.IsWhiteSpace(value[i])) return true;
            return false;
        }

        private static int LastIndexOf(byte[] haystack, byte[] needle)
        {
            if (haystack == null || needle == null || needle.Length == 0 || haystack.Length < needle.Length) return -1;
            for (int start = haystack.Length - needle.Length; start >= 0; start--)
            {
                bool match = true;
                for (int i = 0; i < needle.Length; i++)
                    if (haystack[start + i] != needle[i]) { match = false; break; }
                if (match) return start;
            }
            return -1;
        }

        private static byte[] Gzip(byte[] bytes)
        {
            using (MemoryStream output = new MemoryStream())
            {
                using (GZipStream gz = new GZipStream(output, CompressionMode.Compress, true))
                    gz.Write(bytes, 0, bytes.Length);
                return output.ToArray();
            }
        }

        private static string Sha256Hex(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder text = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        // 顶层键**恰好**是取回端点名的那九个；多一个键少一个键都会被 DIAG_SCHEMA 拒掉。
        private byte[] BuildDiagnosticPackageJson(string log, int logBytes, string logSha256,
            long rangeStart, long rangeEnd, long originalBytes, bool truncated)
        {
            StringBuilder json = new StringBuilder(logBytes + 512);
            json.Append("{\"schema\":\"").Append(DiagnosticSchema).Append('"');
            json.Append(",\"role\":\"").Append(DiagnosticRoleLetter()).Append('"');
            json.Append(",\"protocol\":").Append(WireProtocol.Revision.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"tag\":\"").Append(DiagnosticSessionTag()).Append('"');
            json.Append(",\"scope\":\"").Append(DiagnosticScope).Append('"');
            json.Append(",\"range\":{\"basis\":\"").Append(DiagnosticRangeBasis).Append('"');
            json.Append(",\"start\":").Append(rangeStart.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"end\":").Append(rangeEnd.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"original_bytes\":").Append(originalBytes.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"truncated\":").Append(truncated ? "true" : "false").Append('}');
            json.Append(",\"log\":\"");
            AppendJsonString(json, log);
            json.Append('"');
            json.Append(",\"log_bytes\":").Append(logBytes.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"log_sha256\":\"").Append(logSha256).Append('"');
            json.Append('}');
            return new UTF8Encoding(false).GetBytes(json.ToString());
        }

        private static void AppendJsonString(StringBuilder json, string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': json.Append("\\\""); break;
                    case '\\': json.Append("\\\\"); break;
                    case '\n': json.Append("\\n"); break;
                    case '\r': json.Append("\\r"); break;
                    case '\t': json.Append("\\t"); break;
                    case '\b': json.Append("\\b"); break;
                    case '\f': json.Append("\\f"); break;
                    default:
                        if (c < ' ') json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        // 其余（含全部非 ASCII）原样写 UTF-8：取回端解码后按 UTF-8 重新编码，
                        // 逐字节等于这里写出去的内容，log_sha256 因此仍然对得上。
                        else json.Append(c);
                        break;
                }
            }
        }

        // ------------------------------------------------------------------ 上传通道
        private string UploadDiagnosticPayload(byte[] payload, string fileName)
        {
            string endpoint = cfgDiagEndpoint.Value.TrimEnd('/');
            string token = DiagnosticAuthenticate(endpoint);
            string fileKey = DiagnosticUploadFile(endpoint, fileName, payload, token);
            string messageId = DiagnosticSendFileMessage(endpoint, fileKey, fileName, token);
            if (messageId.Length == 0) throw new InvalidOperationException("上传成功但未返回 message_id。");
            return messageId;
        }

        private string DiagnosticAuthenticate(string endpoint)
        {
            string body = "{\"app_id\":\"" + JsonEscape(cfgDiagAppId.Value) + "\",\"app_secret\":\""
                + JsonEscape(cfgDiagAppSecret.Value) + "\"}";
            string response = DiagnosticPost(endpoint + "/auth/v3/tenant_access_token/internal", body, null,
                "application/json; charset=utf-8");
            long code;
            if (!DiagnosticJsonNumber(response, "code", out code) || code != 0)
                throw new InvalidOperationException("认证失败（平台错误码 " + code.ToString(CultureInfo.InvariantCulture) + "）。");
            string token = DiagnosticJsonString(response, "tenant_access_token");
            if (string.IsNullOrEmpty(token)) throw new InvalidOperationException("认证响应缺少 tenant_access_token。");
            return token;
        }

        private string DiagnosticUploadFile(string endpoint, string fileName, byte[] payload, string token)
        {
            string boundary = "----etgmdiag" + Guid.NewGuid().ToString("N");
            byte[] body = BuildMultipartBody(boundary, fileName, payload);
            string response = DiagnosticPost(endpoint + "/im/v1/files", body, token,
                "multipart/form-data; boundary=" + boundary);
            long code;
            if (!DiagnosticJsonNumber(response, "code", out code) || code != 0)
                throw new InvalidOperationException("文件上传失败（平台错误码 " + code.ToString(CultureInfo.InvariantCulture) + "）。");
            string fileKey = DiagnosticJsonString(response, "file_key");
            if (string.IsNullOrEmpty(fileKey)) throw new InvalidOperationException("文件上传响应缺少 file_key。");
            return fileKey;
        }

        private string DiagnosticSendFileMessage(string endpoint, string fileKey, string fileName, string token)
        {
            string content = "{\"file_key\":\"" + JsonEscape(fileKey) + "\",\"file_name\":\"" + JsonEscape(fileName) + "\"}";
            string body = "{\"receive_id\":\"" + JsonEscape(cfgDiagChatId.Value)
                + "\",\"msg_type\":\"file\",\"content\":\"" + JsonEscape(content) + "\"}";
            string response = DiagnosticPost(endpoint + "/im/v1/messages?receive_id_type=chat_id", body, token,
                "application/json; charset=utf-8");
            long code;
            if (!DiagnosticJsonNumber(response, "code", out code) || code != 0)
                throw new InvalidOperationException("消息发送失败（平台错误码 " + code.ToString(CultureInfo.InvariantCulture) + "）。");
            string messageId = DiagnosticJsonString(response, "message_id");
            if (string.IsNullOrEmpty(messageId)) throw new InvalidOperationException("消息响应缺少 message_id。");
            return messageId;
        }

        private static byte[] BuildMultipartBody(string boundary, string fileName, byte[] payload)
        {
            UTF8Encoding utf8 = new UTF8Encoding(false);
            using (MemoryStream body = new MemoryStream(payload.Length + 1024))
            {
                Action<string> write = delegate(string text) {
                    byte[] bytes = utf8.GetBytes(text);
                    body.Write(bytes, 0, bytes.Length);
                };
                write("--" + boundary + "\r\nContent-Disposition: form-data; name=\"file_type\"\r\n\r\nstream\r\n");
                write("--" + boundary + "\r\nContent-Disposition: form-data; name=\"file_name\"\r\n\r\n"
                    + fileName + "\r\n");
                write("--" + boundary + "\r\nContent-Disposition: form-data; name=\"file\"; filename=\""
                    + fileName + "\"\r\nContent-Type: application/gzip\r\n\r\n");
                body.Write(payload, 0, payload.Length);
                write("\r\n--" + boundary + "--\r\n");
                return body.ToArray();
            }
        }

        // 非 2xx 一律只带 HTTP 状态码：错误正文可能含瞬时 token，不进日志、不进界面、不进报告。
        private static string DiagnosticPost(string url, string body, string token, string contentType)
        {
            return DiagnosticPost(url, new UTF8Encoding(false).GetBytes(body), token, contentType);
        }

        private static string DiagnosticPost(string url, byte[] body, string token, string contentType)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "POST";
            request.ContentType = contentType;
            request.Timeout = DiagnosticHttpTimeoutMs;
            request.ReadWriteTimeout = DiagnosticHttpTimeoutMs;
            request.AllowAutoRedirect = false;
            if (!string.IsNullOrEmpty(token)) request.Headers["Authorization"] = "Bearer " + token;
            request.ContentLength = body.Length;
            using (Stream stream = request.GetRequestStream()) stream.Write(body, 0, body.Length);
            try
            {
                using (WebResponse response = request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    return reader.ReadToEnd();
            }
            catch (WebException e)
            {
                string status = e != null && e.Response != null
                    ? ((int)((HttpWebResponse)e.Response).StatusCode).ToString(CultureInfo.InvariantCulture)
                    : "无响应";
                throw new InvalidOperationException("上传请求失败（HTTP " + status + "）。");
            }
        }

        private static string JsonEscape(string value)
        {
            StringBuilder text = new StringBuilder();
            AppendJsonString(text, value == null ? "" : value);
            return text.ToString();
        }

        // 只取顶层第一个 `"key":`——平台响应里没有同名的嵌套键，够用且不引第三方 JSON 库。
        private static int JsonKeyIndex(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return -1;
            return json.IndexOf("\"" + key + "\":", StringComparison.Ordinal);
        }

        private static string DiagnosticJsonString(string json, string key)
        {
            int at = JsonKeyIndex(json, key);
            if (at < 0) return "";
            int i = at + key.Length + 3;
            while (i < json.Length && (json[i] == ' ' || json[i] == '\t')) i++;
            if (i >= json.Length || json[i] != '"') return "";
            i++;
            StringBuilder text = new StringBuilder();
            while (i < json.Length && json[i] != '"')
            {
                if (json[i] == '\\' && i + 1 < json.Length)
                {
                    char next = json[i + 1];
                    i += 2;
                    switch (next)
                    {
                        case 'n': text.Append('\n'); break;
                        case 'r': text.Append('\r'); break;
                        case 't': text.Append('\t'); break;
                        case 'b': text.Append('\b'); break;
                        case 'f': text.Append('\f'); break;
                        case 'u':
                            if (i + 4 <= json.Length)
                            {
                                int code;
                                if (int.TryParse(json.Substring(i, 4), NumberStyles.HexNumber,
                                    CultureInfo.InvariantCulture, out code)) text.Append((char)code);
                                i += 4;
                            }
                            break;
                        default: text.Append(next); break;
                    }
                    continue;
                }
                text.Append(json[i]);
                i++;
            }
            return text.ToString();
        }

        private static bool DiagnosticJsonNumber(string json, string key, out long value)
        {
            value = 0;
            int at = JsonKeyIndex(json, key);
            if (at < 0) return false;
            int i = at + key.Length + 3;
            while (i < json.Length && (json[i] == ' ' || json[i] == '\t')) i++;
            int start = i;
            if (i < json.Length && (json[i] == '-' || json[i] == '+')) i++;
            while (i < json.Length && json[i] >= '0' && json[i] <= '9') i++;
            if (i == start) return false;
            return long.TryParse(json.Substring(start, i - start), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value);
        }
    }
}
