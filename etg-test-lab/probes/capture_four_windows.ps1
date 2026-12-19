param(
    # 输出目录（默认 build/visual/visual-<时间戳>）
    [string]$OutputDirectory = '',
    # 抓取轮数；配合 -MinSeconds/-MaxSeconds 在随机时间点抓（用户规则：跑测试时随机点截图四窗口）
    [int]$Count = 1,
    [double]$MinSeconds = 3,
    [double]$MaxSeconds = 12,
    # 每次都抓同一批窗口；角色按窗口左上角排序（runner 的布局是 2x2：左上 A、右上 B、左下 C、右下 D）
    [string]$Prefix = 'frames',
    # 默认抓**整个虚拟桌面**（一张图里四个窗口同框）：逐窗口矩形在 DPI 缩放下不可靠
    # （实测：不声明 DPI 得到 655x397 虚拟坐标、声明后又落到桌面空白处），整屏抓取与坐标无关。
    [switch]$FullScreen = $true,
    [switch]$PerWindow
)
$ErrorActionPreference = 'Stop'

# 说明（用户 2026-09-19 规则）：日志看不到的画面内容（模型/精灵朝向、遮挡、特效残留、UI 状态）只能靠截图查。
# 这个脚本不依赖游戏侧配合：直接按窗口矩形抓屏，因此可以在任何时刻对**正在跑**的四端下手。
# 与 runner 的 `-CaptureFrames`（屏障点、由夹具写 PNG）互补：那个能对齐时刻，这个能覆盖随机时刻。

if (-not $OutputDirectory) {
    $project = Split-Path -Parent $PSScriptRoot
    $OutputDirectory = Join-Path $project ('build\visual\visual-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$null = New-Item -ItemType Directory -Path $out -Force

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class EtgWin32 {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    // 撤回记录（2026-09-22）：曾试过 `PrintWindow(PW_RENDERFULLCONTENT=2)` 绕过遮挡，实测会把
    // D3D/Unity 窗口的渲染线程卡住（当次 run 900s 超时）⇒ 保持 CopyFromScreen + HWND_TOPMOST。
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter,
        int x, int y, int cx, int cy, uint flags);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOACTIVATE = 0x0010;
    // DPI 感知：不声明的话 `GetWindowRect` 返回**虚拟化**坐标（实测 960x540 的窗口报成 655x397），
    // 而 `CopyFromScreen` 用物理像素 ⇒ 截出来的是相邻窗口的拼接（首次实测踩到）。
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("shcore.dll")] public static extern int SetProcessDpiAwareness(int value);
}
"@
try { [EtgWin32]::SetProcessDpiAwareness(2) | Out-Null } catch { }
try { [EtgWin32]::SetProcessDPIAware() | Out-Null } catch { }

function Get-EtgWindows {
    $list = @()
    foreach ($process in (Get-Process -Name 'EtG' -ErrorAction SilentlyContinue)) {
        if ($process.MainWindowHandle -eq [IntPtr]::Zero) { continue }
        $rect = New-Object EtgWin32+RECT
        if (-not [EtgWin32]::GetWindowRect($process.MainWindowHandle, [ref]$rect)) { continue }
        $width = $rect.Right - $rect.Left
        $height = $rect.Bottom - $rect.Top
        if ($width -lt 100 -or $height -lt 100) { continue }
        $list += [pscustomobject]@{ pid = $process.Id; handle = $process.MainWindowHandle
            x = $rect.Left; y = $rect.Top; w = $width; h = $height
            visible = [EtgWin32]::IsWindowVisible($process.MainWindowHandle) }
    }
    # 角色映射：按 (行, 列) 排序 —— runner 的 2x2 布局里，左上=A、右上=B、左下=C、右下=D。
    $ordered = @($list | Sort-Object @{Expression={[Math]::Floor($_.y / 300)}}, x)
    $roles = @('A','B','C','D')
    for ($i = 0; $i -lt $ordered.Count; $i++) {
        $ordered[$i] | Add-Member -NotePropertyName role -NotePropertyValue $(if ($i -lt $roles.Count) { $roles[$i] } else { 'R' + $i })
    }
    return $ordered
}

$index = @()
for ($round = 1; $round -le $Count; $round++) {
    if ($round -gt 1) {
        $wait = Get-Random -Minimum ([int]($MinSeconds * 1000)) -Maximum ([int]($MaxSeconds * 1000) + 1)
        Write-Output ("VISUAL-WAIT round={0} seconds={1:0.0}" -f $round, ($wait / 1000.0))
        Start-Sleep -Milliseconds $wait
    }
    $stamp = Get-Date -Format 'HHmmss-fff'
    $windows = @(Get-EtgWindows)
    if ($FullScreen -and -not $PerWindow) {
        Add-Type -AssemblyName System.Windows.Forms
        # 关键（2026-09-19 实测踩到）：逐窗口抓取彼此相差约 0.5 秒，比较时会被**时间偏移**污染
        # （实例：D 端 HUD 显示 `P3 3.5/4`，A/C 端显示 `P3 4/4` —— 无法区分"真不同步"还是"抓的时刻不同"）。
        # 因此整屏模式先把**四个窗口一起**置顶，再抓**一张**整屏图：四端是同一个瞬时，
        # 置顶是为了不被前台窗口遮挡（`CopyFromScreen` 只抓可见像素），抓完撤销置顶。
        foreach ($window in $windows) {
            [EtgWin32]::SetWindowPos($window.handle, [IntPtr]::new(-1), 0, 0, 0, 0,
                [EtgWin32]::SWP_NOMOVE -bor [EtgWin32]::SWP_NOSIZE -bor [EtgWin32]::SWP_NOACTIVATE) | Out-Null
        }
        Start-Sleep -Milliseconds 500
        $virtual = [System.Windows.Forms.SystemInformation]::VirtualScreen
        $bitmap = New-Object System.Drawing.Bitmap($virtual.Width, $virtual.Height)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $graphics.CopyFromScreen($virtual.X, $virtual.Y, 0, 0, (New-Object System.Drawing.Size($virtual.Width, $virtual.Height)))
        $name = "{0}-{1}-desktop.png" -f $Prefix, $stamp
        $path = Join-Path $out $name
        $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        foreach ($window in $windows) {
            [EtgWin32]::SetWindowPos($window.handle, [IntPtr]::new(-2), 0, 0, 0, 0,
                [EtgWin32]::SWP_NOMOVE -bor [EtgWin32]::SWP_NOSIZE -bor [EtgWin32]::SWP_NOACTIVATE) | Out-Null
        }
        # 从这一张同刻整屏图里裁出每个窗口 —— 四张裁图**共享同一瞬时**，可以直接逐像素比较。
        # 另外单独存一份 HUD 区域的 2 倍放大图：四端血条/道具槽这些"只在画面上"的东西原尺寸根本读不清
        # （实测 3840x2160 缩到 1568 宽后，`4/4` 这种小字已经糊掉）。
        foreach ($window in $windows) {
            $crop = New-Object System.Drawing.Bitmap($window.w, $window.h)
            $cropGraphics = [System.Drawing.Graphics]::FromImage($crop)
            $cropGraphics.DrawImage($bitmap, (New-Object System.Drawing.Rectangle(0, 0, $window.w, $window.h)),
                [single]$window.x, [single]$window.y, [single]$window.w, [single]$window.h,
                [System.Drawing.GraphicsUnit]::Pixel)
            $cropName = "{0}-{1}-{2}-pid{3}.png" -f $Prefix, $stamp, $window.role, $window.pid
            $crop.Save((Join-Path $out $cropName), [System.Drawing.Imaging.ImageFormat]::Png)
            $cropGraphics.Dispose(); $crop.Dispose()
            [int]$hudWidth = [Math]::Min(360, [int]$window.w)
            [int]$hudHeight = [Math]::Min(300, [int]$window.h)
            [int]$hudScaledWidth = $hudWidth * 2
            [int]$hudScaledHeight = $hudHeight * 2
            $hud = New-Object System.Drawing.Bitmap($hudScaledWidth, $hudScaledHeight)
            $hudGraphics = [System.Drawing.Graphics]::FromImage($hud)
            $hudGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
            $hudGraphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
            $hudGraphics.DrawImage($bitmap, (New-Object System.Drawing.Rectangle(0, 0, $hudScaledWidth, $hudScaledHeight)),
                [single]$window.x, [single]$window.y, [single]$hudWidth, [single]$hudHeight,
                [System.Drawing.GraphicsUnit]::Pixel)
            $hudName = "{0}-{1}-{2}-hud.png" -f $Prefix, $stamp, $window.role
            $hud.Save((Join-Path $out $hudName), [System.Drawing.Imaging.ImageFormat]::Png)
            $hudGraphics.Dispose(); $hud.Dispose()
            $index += [pscustomobject]@{ round = $round; stamp = $stamp; role = $window.role; pid = $window.pid
                x = $window.x; y = $window.y; w = $window.w; h = $window.h; visible = $window.visible; file = $cropName
                hud = $hudName }
        }
        $graphics.Dispose(); $bitmap.Dispose()
        Write-Output ("VISUAL-CAPTURE round={0} desktop={1}x{2} at={3},{4} windows={5} file={6}" -f `
            $round, $virtual.Width, $virtual.Height, $virtual.X, $virtual.Y, $windows.Count, $name)
        continue
    }
    if ($windows.Count -eq 0) { Write-Output "VISUAL-NONE no visible EtG windows"; break }
    foreach ($window in $windows) {
        # 实测（2026-09-19）：桌面截图会被前台窗口（浏览器）整块遮住 —— `CopyFromScreen` 只抓**可见**像素，
        # 被遮的游戏窗口抓到的是遮挡物。`SetForegroundWindow` 又被系统的焦点保护拒掉（实测截到的还是浏览器），
        # 所以改用 `SetWindowPos(HWND_TOPMOST)` 强制置顶：它不受焦点规则限制，抓完立刻撤销置顶。
        [EtgWin32]::SetWindowPos($window.handle, [IntPtr]::new(-1), 0, 0, 0, 0,
            [EtgWin32]::SWP_NOMOVE -bor [EtgWin32]::SWP_NOSIZE -bor [EtgWin32]::SWP_NOACTIVATE) | Out-Null
        Start-Sleep -Milliseconds 350
        $rect = New-Object EtgWin32+RECT
        if ([EtgWin32]::GetWindowRect($window.handle, [ref]$rect)) {
            $window.x = $rect.Left; $window.y = $rect.Top
            $window.w = $rect.Right - $rect.Left; $window.h = $rect.Bottom - $rect.Top
        }
        $bitmap = New-Object System.Drawing.Bitmap($window.w, $window.h)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $graphics.CopyFromScreen($window.x, $window.y, 0, 0, (New-Object System.Drawing.Size($window.w, $window.h)))
        $name = "{0}-{1}-{2}-pid{3}.png" -f $Prefix, $stamp, $window.role, $window.pid
        $path = Join-Path $out $name
        $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $graphics.Dispose(); $bitmap.Dispose()
        $index += [pscustomobject]@{ round = $round; stamp = $stamp; role = $window.role; pid = $window.pid
            x = $window.x; y = $window.y; w = $window.w; h = $window.h; visible = $window.visible; file = $name }
        Write-Output ("VISUAL-CAPTURE round={0} role={1} pid={2} rect={3},{4} {5}x{6} file={7}" -f `
            $round, $window.role, $window.pid, $window.x, $window.y, $window.w, $window.h, $name)
    }
}
$index | Export-Csv -LiteralPath (Join-Path $out 'index.tsv') -NoTypeInformation -Delimiter "`t"
Write-Output ("VISUAL-DIR " + $out)
