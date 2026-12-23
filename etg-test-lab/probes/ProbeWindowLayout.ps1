param([string]$PrecompiledAssemblyPath)

# Read physical-pixel bounds without activating or moving any user's window.
if ($PrecompiledAssemblyPath) {
    Add-Type -Path $PrecompiledAssemblyPath
} else {
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class ProbeWindowNative {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] private struct MonitorInfo {
        public int Size; public Rect Bounds, Work; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Device;
    }
    public sealed class Display {
        public string device; public bool primary;
        public int left, top, width, height, frameWidth, frameHeight;
        public uint dpi;
    }
    private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, ref Rect bounds, IntPtr data);
    [DllImport("user32.dll", SetLastError=true)] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] public static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern bool AdjustWindowRectExForDpi(ref Rect rect, uint style, bool menu, uint extendedStyle, uint dpi);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    // #241 read-only window state (never activate, move or restore any window).
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    private delegate bool WindowCallback(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr window);
    public static IntPtr FindProcessWindowHandle(uint processId) {
        if (processId == 0) return IntPtr.Zero;
        IntPtr bestUnity = IntPtr.Zero;
        long bestUnityArea = 0;
        IntPtr bestTitled = IntPtr.Zero;
        long bestTitledArea = 0;
        StringBuilder className = new StringBuilder(128);
        WindowCallback callback = delegate(IntPtr window, IntPtr data) {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != processId) return true;
            if (!IsWindowVisible(window)) return true;
            Rect client;
            if (!GetClientRect(window, out client) || client.Right <= 0 || client.Bottom <= 0) return true;
            long area = (long)client.Right * (long)client.Bottom;
            className.Length = 0;
            int classLen = GetClassName(window, className, className.Capacity);
            if (classLen > 0 && string.Equals(className.ToString(), "UnityWndClass", StringComparison.OrdinalIgnoreCase)) {
                if (area > bestUnityArea) {
                    bestUnity = window;
                    bestUnityArea = area;
                }
                return true;
            }
            if (GetWindowTextLength(window) > 0 && area > bestTitledArea) {
                bestTitled = window;
                bestTitledArea = area;
            }
            return true;
        };
        EnumWindows(callback, IntPtr.Zero);
        return bestUnity != IntPtr.Zero ? bestUnity : bestTitled;
    }
    public static Display[] Displays() {
        List<Display> displays = new List<Display>();
        Exception failure = null;
        MonitorCallback callback = delegate(IntPtr monitor, IntPtr dc, ref Rect bounds, IntPtr data) {
            try {
                MonitorInfo info = new MonitorInfo(); info.Size = Marshal.SizeOf(typeof(MonitorInfo));
                uint dpi, dpiY;
                if (!GetMonitorInfo(monitor, ref info) || GetDpiForMonitor(monitor, 0, out dpi, out dpiY) != 0)
                    throw new InvalidOperationException("Cannot inspect test monitor");
                Rect frame = new Rect();
                if (!AdjustWindowRectExForDpi(ref frame, 0x00CF0000, false, 0, dpi))
                    throw new InvalidOperationException("Cannot measure test window frame");
                displays.Add(new Display { device=info.Device, primary=(info.Flags & 1)!=0,
                    left=info.Work.Left, top=info.Work.Top, width=info.Work.Right-info.Work.Left,
                    height=info.Work.Bottom-info.Work.Top, dpi=dpi,
                    frameWidth=frame.Right-frame.Left, frameHeight=frame.Bottom-frame.Top });
                return true;
            } catch (Exception error) { failure=error; return false; }
        };
        bool ok = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        if (failure != null) throw failure;
        if (!ok || displays.Count == 0) throw new InvalidOperationException("Cannot enumerate test monitors");
        return displays.ToArray();
    }
}
'@
}
function New-ProbeSingleScreenFallback {
    # Fallback geometry ONLY for a null/empty monitor enumeration. It is not the measured host:
    # the actual work area is carried by EnumDisplayMonitors when available, and this path is
    # labelled device=fallback-2560x1440 / displaySource=fallback-2560x1440 in the receipt.
    return [pscustomobject]@{device='fallback-2560x1440'; primary=$true; left=0; top=0;
        width=2560; height=1440; frameWidth=16; frameHeight=39; dpi=144}
}
function Test-ProbeWindowOverlap {
    param($A, $B)
    return -not ($A.right -le $B.left -or $B.right -le $A.left -or
        $A.bottom -le $B.top -or $B.bottom -le $A.top)
}
function Select-ProbeWindowGrid {
    param([Parameter(Mandatory)][AllowNull()][AllowEmptyCollection()]$Displays, [ValidateRange(1,4)][int]$RoleCount = 4, [switch]$PrimaryDisplay)
    # PowerShell unwraps a one-element C# array into a scalar. Normalize first, then branch
    # explicitly so a single-screen host never reaches the multi-screen .Count probe.
    $displayList = @($Displays | Where-Object { $null -ne $_ })
    $screenCount = $displayList.Count
    $displaySource = 'enumerated'
    if ($screenCount -eq 0) {
        # StrictMode-safe fallback: a null/empty enumeration must still exercise the side-by-side
        # branch, not crash on $null.Count. The receipt keeps screenCount=0 and displaySource.
        $displayList = @(New-ProbeSingleScreenFallback)
        $displaySource = 'fallback-2560x1440'
    }
    $displayCount = $displayList.Count
    $layout = if ($displayCount -eq 1) { 'single' } else { 'multi' }
    if ($displayCount -eq 1 -and $RoleCount -eq 2) {
        # #85 M3: keep the #84 contract exactly -- client 960x540, outer cell is client plus the
        # DPI-measured frame, columns are computed from the real screen width (never hard-coded).
        # The two cells are placed side by side at the measured work-area origin; exact width/height
        # come from the enumerated display, not from the 2560x1440 fallback.
        $display = $displayList[0]
        $frameWidth = [int]$display.frameWidth
        $frameHeight = [int]$display.frameHeight
        $clientWidth = 960
        $clientHeight = 540
        $cellWidth = $clientWidth + $frameWidth
        $cellHeight = $clientHeight + $frameHeight
        if ($env:ETGM_PROBE_COMPACT_WINDOW -eq '1' -and ($display.width -lt ($cellWidth * 2) -or $display.height -lt $cellHeight)) {
            $clientWidth = 800
            $clientHeight = 450
            $cellWidth = $clientWidth + $frameWidth
            $cellHeight = $clientHeight + $frameHeight
        }
        if ($frameWidth -lt 1 -or $frameHeight -lt 1 -or
            $cellWidth -le $frameWidth -or $cellHeight -le $frameHeight -or
            $display.width -lt ($cellWidth * 2) -or $display.height -lt $cellHeight) {
            throw 'Selected test displays cannot fit all 960x540 windows including borders; no fallback from the selected display policy.'
        }
        $columns = [int][Math]::Min($RoleCount, [Math]::Min(2, [Math]::Floor($display.width / $cellWidth)))
        if ($columns -lt 2) { throw 'Selected test displays cannot fit all 960x540 windows including borders; no fallback from the selected display policy.' }
        $rows = [int][Math]::Ceiling($RoleCount / [double]$columns)
        if ($rows * $cellHeight -gt $display.height) { throw 'Selected test displays cannot fit all 960x540 windows including borders; no fallback from the selected display policy.' }
        $originX = [int]$display.left
        $originY = [int]$display.top
        return [pscustomobject]@{cellWidth=$cellWidth; cellHeight=$cellHeight;
            clientWidth=$clientWidth; clientHeight=$clientHeight;
            dpi=$display.dpi; originX=$originX; originY=$originY; columns=$columns; rows=$rows;
            roleCount=$RoleCount; device=$display.device; primary=$display.primary;
            displayCount=$displayCount; screenCount=$screenCount; displaySource=$displaySource;
            layout='single'; sideBySide=$true; windowCount=2;
            windowOuterWidth=$cellWidth; windowOuterHeight=$cellHeight;
            frameWidth=$frameWidth; frameHeight=$frameHeight;
            workLeft=[int]$display.left; workTop=[int]$display.top;
            workWidth=$display.width; workHeight=$display.height}
    }
    if ($displayCount -eq 1) {
        # A sole display is the only possible host, whether or not Windows flags it primary.
        $candidates = $displayList
    } else {
        # #95 harness fix -- two real defects (not a "make the window launch" shortcut):
        # 1) StrictMode: a bare If-expression result unwraps a one-element pipeline output to a
        #    scalar; the .Count probe below then throws PropertyNotFoundException under
        #    Set-StrictMode -Version 2.0 (ProbeBossRoutePlan.ps1 sets it and probes dot-source
        #    this file). @() keeps the candidate list an array on every candidate count -- this
        #    part is unrelated to display choice and stays regardless of the selection ruling.
        # 2) Display topology is not a constant: the historical baseline (SCREENS=1 / frame
        #    22x56 / dpi 144) must not be assumed. Selection follows the measured flags, never
        #    the enumeration order, so an N-screen host is handled as measured.
        # Selection ruling (user, supersedes the earlier revision of this fix): with a secondary
        # display the test windows belong on the SECONDARY display; the primary is used only when
        # no secondary exists. An earlier revision defaulted every multi-screen host to primary --
        # that ruling was OVERTURNED by the user and must not be restored.
        $primary = @($displayList | Where-Object primary)
        $secondary = @($displayList | Where-Object { -not $_.primary })
        if ($PrimaryDisplay -or -not @($secondary).Count) { $candidates = @($primary) }
        else { $candidates = @($secondary) }
    }
    foreach ($display in $candidates) {
        $cellW = 960 + $display.frameWidth
        $cellH = 540 + $display.frameHeight
        $columns = [int][Math]::Min($RoleCount, [Math]::Min(2, [Math]::Floor($display.width / $cellW)))
        if ($columns -lt 1) { continue }
        if ($display.height -gt $display.width -and $RoleCount * $cellH -le $display.height) { $columns = 1 }
        $rows = [int][Math]::Ceiling($RoleCount / [double]$columns)
        if ($rows * $cellH -gt $display.height) { continue }
        return [pscustomobject]@{cellWidth=$cellW; cellHeight=$cellH; clientWidth=960; clientHeight=540;
            dpi=$display.dpi; originX=[int]$display.left; originY=[int]$display.top; columns=$columns; rows=$rows;
            roleCount=$RoleCount; device=$display.device; primary=$display.primary;
            displayCount=$displayCount; screenCount=$screenCount; displaySource=$displaySource;
            layout=$layout; sideBySide=$false; windowCount=$RoleCount;
            windowOuterWidth=$cellW; windowOuterHeight=$cellH;
            frameWidth=[int]$display.frameWidth; frameHeight=[int]$display.frameHeight;
            workLeft=[int]$display.left; workTop=[int]$display.top;
            workWidth=$display.width; workHeight=$display.height}
    }
    throw 'Selected test displays cannot fit all 960x540 windows including borders; no fallback from the selected display policy.'
}
function Get-ProbeWindowLayoutSummary {
    param([AllowNull()][AllowEmptyCollection()]$Windows, [int]$ExpectedCount = 2, $Grid, [string]$Failure = '')
    $entries = @($Windows | Where-Object { $null -ne $_ })
    $gridKnown = $null -ne $Grid
    $screenLeft = if ($gridKnown -and $null -ne $Grid.PSObject.Properties['workLeft']) { [int]$Grid.workLeft } else { $null }
    $screenTop = if ($gridKnown -and $null -ne $Grid.PSObject.Properties['workTop']) { [int]$Grid.workTop } else { $null }
    $screenWidth = if ($gridKnown -and $null -ne $Grid.PSObject.Properties['workWidth']) { [int]$Grid.workWidth } else { $null }
    $screenHeight = if ($gridKnown -and $null -ne $Grid.PSObject.Properties['workHeight']) { [int]$Grid.workHeight } else { $null }
    $boundsKnown = $gridKnown -and $null -ne $screenLeft -and $null -ne $screenTop -and
        $null -ne $screenWidth -and $null -ne $screenHeight -and $screenWidth -gt 0 -and $screenHeight -gt 0
    $isSideBySide = $gridKnown -and $null -ne $Grid.PSObject.Properties['sideBySide'] -and [bool]$Grid.sideBySide
    # allOnScreen is measured against the actual monitor work area carried by the preflight grid.
    # When the grid is absent we keep bounds null and allOnScreen unknown; never fabricate a 2560x1440
    # rectangle and then call the result "derived".
    $boundsLeft = if ($boundsKnown) { $screenLeft } else { $null }
    $boundsTop = if ($boundsKnown) { $screenTop } else { $null }
    $boundsWidth = if ($boundsKnown) { $screenWidth } else { $null }
    $boundsHeight = if ($boundsKnown) { $screenHeight } else { $null }
    $overlap = $false
    for ($i = 0; $i -lt $entries.Count; $i++) {
        for ($j = $i + 1; $j -lt $entries.Count; $j++) {
            if (Test-ProbeWindowOverlap $entries[$i] $entries[$j]) { $overlap = $true }
        }
    }
    $allVisible = $entries.Count -eq $ExpectedCount -and @($entries | Where-Object { $_.visible -ne $true }).Count -eq 0
    $allNonZero = $entries.Count -eq $ExpectedCount -and @($entries | Where-Object {
        ([int]$_.right - [int]$_.left) -le 0 -or ([int]$_.bottom - [int]$_.top) -le 0
    }).Count -eq 0
    $allOnScreen = if ($boundsKnown) {
        $entries.Count -eq $ExpectedCount -and @($entries | Where-Object {
            [int]$_.left -lt $boundsLeft -or [int]$_.top -lt $boundsTop -or
            [int]$_.right -gt ($boundsLeft + $boundsWidth) -or [int]$_.bottom -gt ($boundsTop + $boundsHeight)
        }).Count -eq 0
    } else { $null }
    $windowCount = $entries.Count
    # Existing runner failure vocabulary; the runner throws WINDOW_OUTSIDE_TEST_CELL <role> for a
    # post-launch layout rejection, so the summary uses the same code instead of inventing a new one.
    $code = if ($windowCount -ne $ExpectedCount -or -not $allVisible -or -not $allNonZero -or
        $overlap -or -not $allOnScreen) { 'WINDOW_OUTSIDE_TEST_CELL' } else { '' }
    if (-not [string]::IsNullOrEmpty($Failure)) { $code = $Failure }
    return [pscustomobject]@{
        schema = 1
        layoutPreflight = $true
        productAcceptance = $false
        ticketAcceptance = $false
        screenCount = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['screenCount']) { [int]$Grid.screenCount } else { 0 }
        displayCount = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['displayCount']) { [int]$Grid.displayCount } else { 0 }
        displaySource = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['displaySource']) { [string]$Grid.displaySource } else { 'unknown' }
        layout = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['layout']) { [string]$Grid.layout } else { 'unknown' }
        sideBySide = $isSideBySide
        columns = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['columns']) { [int]$Grid.columns } else { 0 }
        cellWidth = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['cellWidth']) { [int]$Grid.cellWidth } else { 0 }
        cellHeight = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['cellHeight']) { [int]$Grid.cellHeight } else { 0 }
        clientWidth = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['clientWidth']) { [int]$Grid.clientWidth } else { 0 }
        clientHeight = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['clientHeight']) { [int]$Grid.clientHeight } else { 0 }
        frameWidth = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['frameWidth']) { [int]$Grid.frameWidth } else { 0 }
        frameHeight = if ($null -ne $Grid -and $null -ne $Grid.PSObject.Properties['frameHeight']) { [int]$Grid.frameHeight } else { 0 }
        boundsKnown = $boundsKnown
        screenBounds = [ordered]@{left=$boundsLeft; top=$boundsTop
            right=$(if ($boundsKnown) { $boundsLeft + $boundsWidth } else { $null })
            bottom=$(if ($boundsKnown) { $boundsTop + $boundsHeight } else { $null })}
        physicalScreenBounds = [ordered]@{left=$screenLeft; top=$screenTop
            right=$(if ($boundsKnown) { $screenLeft + $screenWidth } else { $null })
            bottom=$(if ($boundsKnown) { $screenTop + $screenHeight } else { $null })}
        expectedWindowCount = $ExpectedCount
        windowCount = $windowCount
        allVisible = $allVisible
        allNonZero = $allNonZero
        overlap = $overlap
        overlapDerived = $true
        overlapFormula = 'rectangles intersect when A.left < B.right and B.left < A.right and A.top < B.bottom and B.top < A.bottom'
        overlapSource = 'Get-ProbeWindowState/GetWindowRect for every candidate HWND'
        allOnScreen = $allOnScreen
        allOnScreenDerived = $boundsKnown
        allOnScreenFormula = 'left >= workLeft and top >= workTop and right <= workLeft+workWidth and bottom <= workTop+workHeight'
        allOnScreenSource = if ($boundsKnown) { 'ProbeWindowNative.EnumDisplayMonitors work area plus GetWindowRect' }
            else { 'unavailable: preflight grid/work area missing; bounds kept null, not a fabricated 2560x1440 rectangle' }
        passed = [string]::IsNullOrEmpty($code)
        code = $code
        failure = $Failure
        capturedUtc = [DateTime]::UtcNow.ToString('o')
        windows = @($entries)
    }
}
function Get-ProbeWindowGrid {
    param([ValidateRange(1,4)][int]$RoleCount = 4, [switch]$PrimaryDisplay)
    $previous = [ProbeWindowNative]::SetThreadDpiAwarenessContext([IntPtr]::new(-4))
    if ($previous -eq [IntPtr]::Zero) { throw 'Unable to measure physical window bounds.' }
    try {
        Select-ProbeWindowGrid -Displays ([ProbeWindowNative]::Displays()) -RoleCount $RoleCount -PrimaryDisplay:$PrimaryDisplay
    } finally { $null = [ProbeWindowNative]::SetThreadDpiAwarenessContext($previous) }
}
function Set-ProbeWindowGridLargeCell {
    # #365: one window of the two-role single-screen pair runs at a large client (default 1920x1080), so one
    # UI capture session covers both acceptance sizes. The other window keeps the #84/#85 960x540 cell; the
    # two cells stay left to right in role order, never overlap, and must fit the measured work area.
    param([Parameter(Mandatory)]$Grid, [ValidateRange(0,1)][int]$Index, [int]$ClientWidth = 1920, [int]$ClientHeight = 1080)
    if (-not $Grid.sideBySide -or [int]$Grid.roleCount -ne 2) { throw 'A large test window needs the two-role side-by-side layout.' }
    $largeCellWidth = $ClientWidth + [int]$Grid.frameWidth
    $largeCellHeight = $ClientHeight + [int]$Grid.frameHeight
    if ($ClientWidth -lt [int]$Grid.clientWidth -or $ClientHeight -lt [int]$Grid.clientHeight -or
        $largeCellWidth + [int]$Grid.cellWidth -gt [int]$Grid.workWidth -or $largeCellHeight -gt [int]$Grid.workHeight) {
        throw ('Selected test display cannot fit a {0}x{1} window beside a {2}x{3} window including borders.' -f
            $ClientWidth, $ClientHeight, $Grid.clientWidth, $Grid.clientHeight)
    }
    foreach ($pair in @(@('largeIndex', $Index), @('largeClientWidth', $ClientWidth), @('largeClientHeight', $ClientHeight),
            @('largeCellWidth', $largeCellWidth), @('largeCellHeight', $largeCellHeight))) {
        $Grid | Add-Member -NotePropertyName $pair[0] -NotePropertyValue $pair[1] -Force
    }
    return $Grid
}
function Get-ProbeWindowCell {
    param([int]$Index, $Grid)
    if ($Index -lt 0 -or $Index -ge $Grid.roleCount) { throw 'Invalid test window index.' }
    $large = if ($null -ne $Grid.PSObject.Properties['largeIndex']) { [int]$Grid.largeIndex } else { -1 }
    if ($large -lt 0) {
        return [pscustomobject]@{
            x=$Grid.originX + ($Index % $Grid.columns) * $Grid.cellWidth
            y=$Grid.originY + [int][Math]::Floor($Index / $Grid.columns) * $Grid.cellHeight
            width=$Grid.cellWidth; height=$Grid.cellHeight
            clientWidth=$Grid.clientWidth; clientHeight=$Grid.clientHeight
        }
    }
    # #365 pair: index 1 starts right after index 0's cell, whichever of the two is the large one.
    $firstWidth = if ($large -eq 0) { [int]$Grid.largeCellWidth } else { [int]$Grid.cellWidth }
    $isLarge = $Index -eq $large
    [pscustomobject]@{
        x=$Grid.originX + $(if ($Index -eq 0) { 0 } else { $firstWidth })
        y=$Grid.originY
        width=$(if ($isLarge) { [int]$Grid.largeCellWidth } else { [int]$Grid.cellWidth })
        height=$(if ($isLarge) { [int]$Grid.largeCellHeight } else { [int]$Grid.cellHeight })
        clientWidth=$(if ($isLarge) { [int]$Grid.largeClientWidth } else { [int]$Grid.clientWidth })
        clientHeight=$(if ($isLarge) { [int]$Grid.largeClientHeight } else { [int]$Grid.clientHeight })
    }
}
function Get-ProbeProcessWindowHandle {
    param($Process)
    if ($null -eq $Process) { return [IntPtr]::Zero }
    try {
        if ([ProbeWindowNative].GetMethod('FindProcessWindowHandle')) {
            $resolved = [ProbeWindowNative]::FindProcessWindowHandle([uint32]$Process.Id)
            if ($resolved -ne [IntPtr]::Zero) { return $resolved }
        }
    } catch { }
    return $Process.MainWindowHandle
}
function Get-ProbeWindowEvidence {
    param($Process, [int]$Index, $Grid)
    $handle = Get-ProbeProcessWindowHandle -Process $Process
    if ($handle -eq [IntPtr]::Zero) { return $null }
    $previous = [ProbeWindowNative]::SetThreadDpiAwarenessContext([IntPtr]::new(-4))
    if ($previous -eq [IntPtr]::Zero) { throw 'Unable to inspect physical window bounds.' }
    try {
        [uint32]$windowPid = 0
        $null = [ProbeWindowNative]::GetWindowThreadProcessId($handle, [ref]$windowPid)
        if ($windowPid -ne $Process.Id) { throw 'Window ownership changed.' }
        $outer = New-Object ProbeWindowNative+Rect
        $client = New-Object ProbeWindowNative+Rect
        if (-not [ProbeWindowNative]::GetWindowRect($handle, [ref]$outer) -or
            -not [ProbeWindowNative]::GetClientRect($handle, [ref]$client)) { throw 'Cannot inspect owned game window.' }
        $cell = Get-ProbeWindowCell -Index $Index -Grid $Grid
        $x = $cell.x
        $y = $cell.y
        $fits = $outer.Left -ge $x -and $outer.Top -ge $y -and
            $outer.Right -le ($x + $cell.width) -and $outer.Bottom -le ($y + $cell.height) -and
            $client.Right -eq $cell.clientWidth -and $client.Bottom -eq $cell.clientHeight
        # #241 read-only foreground/minimized/visible flags (no activation, no move).
        $foreground = ([ProbeWindowNative]::GetForegroundWindow() -eq $handle)
        $minimized = [ProbeWindowNative]::IsIconic($handle)
        $visible = [ProbeWindowNative]::IsWindowVisible($handle)
        return [pscustomobject]@{pid=$windowPid; hwnd=$handle.ToInt64(); fits=$fits;
            layoutPreflight=$true; productAcceptance=$false; ticketAcceptance=$false;
            clientIs960x540=($client.Right -eq 960 -and $client.Bottom -eq 540);
            foreground=$foreground; minimized=$minimized;
            visible=$visible; left=$outer.Left; top=$outer.Top;
            right=$outer.Right; bottom=$outer.Bottom; clientWidth=$client.Right; clientHeight=$client.Bottom}
    } finally { $null = [ProbeWindowNative]::SetThreadDpiAwarenessContext($previous) }
}
function Get-ProbeWindowState {
    param($Process)
    # Read-only. Returns $null when the process has no window (exited / hidden before boot);
    # callers record that as-is and never activate, move or restore a window.
    if ($null -eq $Process) { return $null }
    try {
        if ($Process.HasExited) { return $null }
        $handle = Get-ProbeProcessWindowHandle -Process $Process
        if ($handle -eq [IntPtr]::Zero) { return $null }
        $previous = [ProbeWindowNative]::SetThreadDpiAwarenessContext([IntPtr]::new(-4))
        if ($previous -eq [IntPtr]::Zero) { return $null }
        try {
            [uint32]$windowPid = 0
            $null = [ProbeWindowNative]::GetWindowThreadProcessId($handle, [ref]$windowPid)
            if ($windowPid -ne $Process.Id) { return $null }
            $outer = New-Object ProbeWindowNative+Rect
            $client = New-Object ProbeWindowNative+Rect
            $outerOk = [ProbeWindowNative]::GetWindowRect($handle, [ref]$outer)
            $clientOk = [ProbeWindowNative]::GetClientRect($handle, [ref]$client)
            if (-not $outerOk -or -not $clientOk) { return $null }
            return [pscustomobject]@{
                pid=$windowPid; handle=$handle.ToInt64()
                foreground=([ProbeWindowNative]::GetForegroundWindow() -eq $handle)
                minimized=[ProbeWindowNative]::IsIconic($handle)
                visible=[ProbeWindowNative]::IsWindowVisible($handle)
                left=$outer.Left; top=$outer.Top; right=$outer.Right; bottom=$outer.Bottom
                clientWidth=$client.Right; clientHeight=$client.Bottom
            }
        } finally { $null = [ProbeWindowNative]::SetThreadDpiAwarenessContext($previous) }
    } catch { return $null }
}
function Write-ProbeWindowEvidence {
    param([string]$Path, [string]$Phase, $Entries)
    # Appends TSV rows: phase role pid handle visible minimized foreground left top right bottom
    # clientWidth clientHeight capturedUtc. Read-only evidence; failures only warn and never block
    # cleanup. Pairwise overlap is computed by Get-ProbeWindowLayoutSummary, not in this TSV writer.
    try {
        $rows = @($Entries | Where-Object { $null -ne $_ })
        if ($rows.Count -eq 0) { $rows = @($null) }
        $directory = Split-Path -Parent $Path
        if ($directory -and -not (Test-Path -LiteralPath $directory)) { $null = New-Item -ItemType Directory -Path $directory -Force }
        $header = @('phase','role','pid','handle','visible','minimized','foreground','left','top','right','bottom','clientWidth','clientHeight','capturedUtc') -join "`t"
        if (-not (Test-Path -LiteralPath $Path)) { Set-Content -LiteralPath $Path -Value $header -Encoding UTF8 }
        $utc = [datetime]::UtcNow.ToString('O')
        foreach ($row in $rows) {
            if ($null -eq $row) {
                $line = @($Phase,'unknown','0','0','False','False','False','0','0','0','0','0','0',$utc) -join "`t"
            } else {
                $line = @($Phase, $row.role, $row.pid, $row.handle, $row.visible, $row.minimized,
                    $row.foreground, $row.left, $row.top, $row.right, $row.bottom,
                    $row.clientWidth, $row.clientHeight, $utc) -join "`t"
            }
            Add-Content -LiteralPath $Path -Value $line -Encoding UTF8
        }
    } catch { Write-Warning ('window-evidence write failed: ' + $_.Exception.Message) }
}
