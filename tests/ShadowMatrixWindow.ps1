# Requires ProbeRunRules.ps1 and the read-only ProbeWindowLayout.ps1.
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class MatrixWindowNative {
    [DllImport("user32.dll", SetLastError=true)]
    public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
'@

function Set-MatrixOwnedWindow {
    param([Parameter(Mandatory)]$Owner)
    if ($Owner.role -notin 'A','B') { throw 'Unknown matrix window role.' }
    $proc = $Owner.process
    $proc.Refresh()
    if ($proc.HasExited -or -not (Test-ProbeOwnedProcessIdentity -ProcessId $Owner.pid -StartedAt $Owner.start -Executable $Owner.executable `
            -CurrentProcessId $proc.Id -CurrentStartedAt $proc.StartTime -CurrentExecutable $proc.Path)) {
        throw 'Matrix window process ownership mismatch.'
    }
    $y = if ($Owner.role -eq 'A') { 0 } else { 540 }
    $previous = [ProbeWindowNative]::SetThreadDpiAwarenessContext([IntPtr]::new(-4))
    if ($previous -eq [IntPtr]::Zero) { throw 'Matrix window physical DPI context unavailable.' }
    try {
        $handle = $proc.MainWindowHandle
        [uint32]$actual = 0
        if ($handle -eq [IntPtr]::Zero -or [ProbeWindowNative]::GetWindowThreadProcessId($handle,[ref]$actual) -eq 0 -or $actual -ne $Owner.pid) {
            throw 'Matrix main HWND does not belong to the owned PID.'
        }
        # NOSIZE | NOZORDER | NOACTIVATE: do not resize, focus, or change stacking of any window.
        if (-not [MatrixWindowNative]::SetWindowPos($handle,[IntPtr]::Zero,0,$y,0,0,0x15)) {
            throw "SetWindowPos failed for owned role $($Owner.role): $([Runtime.InteropServices.Marshal]::GetLastWin32Error())"
        }
        $w = Get-ProbeWindowState $proc
        $w | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Owner.runtime 'window.json')
        if (-not $w -or $w.handle -ne $handle.ToInt64() -or $w.pid -ne $Owner.pid -or -not $w.visible -or $w.minimized -or
            $w.left -ne 0 -or $w.top -ne $y -or $w.right -ne 960 -or $w.bottom -ne ($y+540) -or
            $w.clientWidth -ne 960 -or $w.clientHeight -ne 540) {
            throw ("Physical window mismatch on $($Owner.role): " + ($w | ConvertTo-Json -Compress))
        }
        return $w
    } finally { $null = [ProbeWindowNative]::SetThreadDpiAwarenessContext($previous) }
}
