#requires -Version 7
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeWindowLayout.ps1')
. (Join-Path $PSScriptRoot 'ShadowMatrixWindow.ps1')
$root = Join-Path (Split-Path -Parent $PSScriptRoot) ('build\matrix-window-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $root
$owners = @()
try {
    foreach ($role in 'A','B') {
        $runtime = (New-Item -ItemType Directory -Path (Join-Path $root $role)).FullName
        # Two private, borderless WinForms; short upper bound in case the parent is interrupted.
        $code = @'
Add-Type -AssemblyName System.Windows.Forms
$form = [Windows.Forms.Form]::new(); $form.FormBorderStyle='None'; $form.StartPosition='Manual'
$form.Text='Matrix layout fixture ROLE'; $form.Bounds=[Drawing.Rectangle]::new(40,60,960,540)
$t=[Windows.Forms.Timer]::new(); $t.Interval=30000; $t.add_Tick({$form.Close()}); $t.Start()
$form.ShowDialog() | Out-Null
'@.Replace('ROLE',$role)
        $exe = (Get-Process -Id $PID).Path
        $info = [Diagnostics.ProcessStartInfo]::new($exe)
        $info.UseShellExecute=$false; $info.CreateNoWindow=$true
        foreach ($a in @('-NoProfile','-NonInteractive','-EncodedCommand',[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($code)))) { $info.ArgumentList.Add($a) }
        $proc = [Diagnostics.Process]::Start($info)
        $owner = [pscustomobject]@{role=$role; pid=$proc.Id; start=$proc.StartTime; executable=$exe; process=$proc; runtime=$runtime}; $owners += $owner
        $deadline=[datetime]::UtcNow.AddSeconds(12)
        do { $proc.Refresh(); if ($proc.HasExited -or [datetime]::UtcNow -gt $deadline){throw "No owned test HWND: $role"}; if($proc.MainWindowHandle -ne [IntPtr]::Zero){break}; Start-Sleep -Milliseconds 50 } while ($true)
    }
    $bad=$owners[1].PSObject.Copy(); $bad.pid=$owners[0].pid
    $untouched=Get-ProbeWindowState $owners[1].process
    try { $null=Set-MatrixOwnedWindow $bad; throw 'Wrong owner accepted.' }
    catch { if ($_.Exception.Message -ne 'Matrix window process ownership mismatch.') {throw} }
    $again=Get-ProbeWindowState $owners[1].process
    if ($untouched.left -ne $again.left -or $untouched.top -ne $again.top){throw 'Ownership rejection moved B.'}
    foreach($o in $owners){$w=Set-MatrixOwnedWindow $o; "Owned $($o.role) pid=$($w.pid) bounds=$($w.left),$($w.top),$($w.right),$($w.bottom)"}
    $badReadback = $false
    try {
        # Do not fake SetWindowPos or take over a foreign HWND: only corrupt the measured sample to test its consumer.
        & { function Get-ProbeWindowState($Process) { [pscustomobject]@{handle=$Process.MainWindowHandle.ToInt64();pid=$Process.Id;visible=$true;minimized=$false;left=0;top=0;right=960;bottom=540;clientWidth=960;clientHeight=540} }; $null=Set-MatrixOwnedWindow $owners[1] }
    } catch { if ($_.Exception.Message -notlike 'Physical window mismatch on B:*'){throw}; $badReadback=$true }
    if (-not $badReadback){throw 'Incorrect lower-window readback accepted.'}
    $null=Set-MatrixOwnedWindow $owners[1] # keep the final B receipt as measured, not the negative control
    "MATRIX_WINDOW_TEST twoRealWindows=true wrongPidRejected=true wrongReadbackRejected=true unityExecuted=false output=$root"
} finally {
    foreach($o in $owners) { $stop=Stop-ProbeOwnedProcess -Process $o.process -StartedAt $o.start -Executable $o.executable; $o.process.Dispose(); if($stop){Write-Error $stop} }
}
