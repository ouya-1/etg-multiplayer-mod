param(
    # Lists the live game windows, and (optionally) moves/resizes one of them.
    # Temporary P5-27 helper: an oversized window is how a 1440p render is produced on this machine.
    [int]$TargetPid = 0,
    [string]$Tag = '',
    [int]$X = [int]::MinValue,
    [int]$Y = [int]::MinValue,
    [int]$ClientWidth = 0,
    [int]$ClientHeight = 0
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class P527Win32 {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter,
        int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("shcore.dll")] public static extern int SetProcessDpiAwareness(int value);
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_NOSENDCHANGING = 0x0400;
}
"@
try { [P527Win32]::SetProcessDpiAwareness(2) | Out-Null } catch { }
try { [P527Win32]::SetProcessDPIAware() | Out-Null } catch { }

foreach ($process in (Get-Process -Name 'EtG' -ErrorAction SilentlyContinue)) {
    if ($process.MainWindowHandle -eq [IntPtr]::Zero) { continue }
    $handle = $process.MainWindowHandle
    $window = New-Object P527Win32+RECT
    $client = New-Object P527Win32+RECT
    [P527Win32]::GetWindowRect($handle, [ref]$window) | Out-Null
    [P527Win32]::GetClientRect($handle, [ref]$client) | Out-Null
    $frameW = ($window.Right - $window.Left) - $client.Right
    $frameH = ($window.Bottom - $window.Top) - $client.Bottom
    Write-Output ("P527-WINDOW pid={0} windowRect={1},{2} {3}x{4} client={5}x{6} frame={7}x{8} title='{9}'" -f `
        $process.Id, $window.Left, $window.Top, ($window.Right - $window.Left), ($window.Bottom - $window.Top),
        $client.Right, $client.Bottom, $frameW, $frameH, $process.MainWindowTitle)
    $matchesTarget = ($TargetPid -ne 0 -and $process.Id -eq $TargetPid) -or ($Tag -ne '' -and $process.MainWindowTitle -like "*$Tag*")
    if (-not $matchesTarget) { continue }
    if ($ClientWidth -le 0 -or $ClientHeight -le 0) { continue }
    $targetX = if ($X -ne [int]::MinValue) { $X } else { $window.Left }
    $targetY = if ($Y -ne [int]::MinValue) { $Y } else { $window.Top }
    $ok = [P527Win32]::SetWindowPos($handle, [IntPtr]::Zero, $targetX, $targetY,
        $ClientWidth + $frameW, $ClientHeight + $frameH,
        [P527Win32]::SWP_NOZORDER -bor [P527Win32]::SWP_NOACTIVATE)
    Start-Sleep -Milliseconds 800
    $after = New-Object P527Win32+RECT
    $afterClient = New-Object P527Win32+RECT
    [P527Win32]::GetWindowRect($handle, [ref]$after) | Out-Null
    [P527Win32]::GetClientRect($handle, [ref]$afterClient) | Out-Null
    Write-Output ("P527-RESIZE pid={0} ok={1} requested={2}x{3} at={4},{5} nowWindow={6},{7} {8}x{9} nowClient={10}x{11}" -f `
        $process.Id, $ok, $ClientWidth, $ClientHeight, $targetX, $targetY,
        $after.Left, $after.Top, ($after.Right - $after.Left), ($after.Bottom - $after.Top),
        $afterClient.Right, $afterClient.Bottom)
}
