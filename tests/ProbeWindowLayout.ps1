# Read physical-pixel bounds without activating or moving any user's window.
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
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
function Select-ProbeWindowGrid {
    param([Parameter(Mandatory)]$Displays, [ValidateRange(1,4)][int]$RoleCount = 4, [switch]$PrimaryDisplay)
    $candidates = if ($PrimaryDisplay) { @($Displays | Where-Object primary) }
        else { @($Displays | Where-Object { -not $_.primary } | Sort-Object device) }
    if (-not $PrimaryDisplay -and -not $candidates.Count) { $candidates = @($Displays | Where-Object primary) }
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
            workWidth=$display.width; workHeight=$display.height}
    }
    throw 'Selected test displays cannot fit all 960x540 windows including borders; no fallback from the selected display policy.'
}
function Get-ProbeWindowGrid {
    param([ValidateRange(1,4)][int]$RoleCount = 4, [switch]$PrimaryDisplay)
    $previous = [ProbeWindowNative]::SetThreadDpiAwarenessContext([IntPtr]::new(-4))
    if ($previous -eq [IntPtr]::Zero) { throw 'Unable to measure physical window bounds.' }
    try {
        Select-ProbeWindowGrid -Displays ([ProbeWindowNative]::Displays()) -RoleCount $RoleCount -PrimaryDisplay:$PrimaryDisplay
    } finally { $null = [ProbeWindowNative]::SetThreadDpiAwarenessContext($previous) }
}
function Get-ProbeWindowCell {
    param([int]$Index, $Grid)
    if ($Index -lt 0 -or $Index -ge $Grid.roleCount) { throw 'Invalid test window index.' }
    [pscustomobject]@{
        x=$Grid.originX + ($Index % $Grid.columns) * $Grid.cellWidth
        y=$Grid.originY + [int][Math]::Floor($Index / $Grid.columns) * $Grid.cellHeight
    }
}
function Get-ProbeWindowEvidence {
    param($Process, [int]$Index, $Grid)
    $handle = $Process.MainWindowHandle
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
            $outer.Right -le ($x + $Grid.cellWidth) -and $outer.Bottom -le ($y + $Grid.cellHeight) -and
            $client.Right -eq $Grid.clientWidth -and $client.Bottom -eq $Grid.clientHeight
        # #241 read-only foreground/minimized/visible flags (no activation, no move).
        $foreground = ([ProbeWindowNative]::GetForegroundWindow() -eq $handle)
        $minimized = [ProbeWindowNative]::IsIconic($handle)
        $visible = [ProbeWindowNative]::IsWindowVisible($handle)
        return [pscustomobject]@{pid=$windowPid; fits=$fits; foreground=$foreground; minimized=$minimized;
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
        $handle = $Process.MainWindowHandle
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
    # cleanup. No overlay/overlap computation is done here (ticket ask 4 occlusion is UNCOVERED).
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
