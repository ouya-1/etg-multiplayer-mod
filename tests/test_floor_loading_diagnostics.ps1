$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerFloors.cs'))
$match = [regex]::Match($source,
    '(?s)        private void CaptureNativeFloorError\(.*?(?=\r?\n        private void TickExplicitFloor)')
if (-not $match.Success) { throw 'Native floor error callback not found' }
$invokeCatch = [regex]::Match($source,
    '(?ms)^            catch \(Exception error\)\r?\n            \{(?=[^{}]*TraceFloorTransition\("native-invoke-failed"\);).*?^            \}')
if (-not $invokeCatch.Success) { throw 'Native invoke failure handler not found' }
$mod = [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerMod.cs'))
$fileMethods = foreach ($name in 'LogCritical', 'WriteFileLog', 'FlushFileLog', 'DisableFileLog') {
    $method = [regex]::Match($mod, '(?ms)^        private void ' + $name + '\([^\r\n]*\)\r?\n        \{.*?^        \}')
    if (-not $method.Success) { throw "Missing product log method: $name" }
    $method.Value
}

# Execute the product callback with only its logging/session dependencies stubbed.
Add-Type -TypeDefinition @"
using System;
using System.IO;
public enum LogType { Error, Assert, Warning, Log, Exception }
public class FloorLogProbe {
    private class Floor { public int generation = 2; public uint epoch = 9; }
    private bool sessionStarted = true, IsClient = true;
    private Floor clientLoadingFloor = new Floor();
    private int clientNativeLoadErrors;
    private MemoryStream bytes = new MemoryStream();
    private StreamWriter fileLog;
    private const float FileLogFlushSeconds = 1f;
    private float fileLogFlushIn = FileLogFlushSeconds, followLoadTimer;
    private bool fileLogDirty;
    private static class Log {
        public static void LogError(string message) { }
        public static void LogWarning(string message) { }
    }
    private void ProfileLog() { }
    private void LogBoth(string message) { WriteFileLog(message, false); }
    private void TraceFloorTransition(string reason) { LogBoth(reason); }
    public FloorLogProbe() { fileLog = new StreamWriter(bytes); LogBoth("prior buffered line"); }
    public void Emit(LogType type) { CaptureNativeFloorError("native failure", "native stack", type); }
    public void FailNativeInvoke() {
        try { throw new InvalidOperationException("injected native loader failure"); }
        $($invokeCatch.Value)
    }
    public bool RetryScheduled { get { return clientLoadingFloor == null && followLoadTimer == 1.5f; } }
    public float UntilFlush { get { return fileLogFlushIn; } }
    public int Count { get { return clientNativeLoadErrors; } }
    public string Text { get { return System.Text.Encoding.UTF8.GetString(bytes.ToArray()); } }
    public void Session(bool value) { sessionStarted = value; }
    public void Client(bool value) { IsClient = value; }
    public void Loading(bool value) { clientLoadingFloor = value ? new Floor() : null; }
    public void MissingWriter() { fileLog = null; }
    public void CloseWriter() { fileLog.Dispose(); }
$($match.Value)
$($fileMethods -join "`n")
}
"@

$script:checks = 0
function Check([bool]$ok, [string]$name) {
    if (-not $ok) { throw "FAIL $name" }
    $script:checks++
    Write-Host "PASS $name"
}
$probe = [FloorLogProbe]::new()
$probe.Emit([LogType]::Log)
$probe.Emit([LogType]::Warning)
Check ($probe.Count -eq 0) 'ordinary messages excluded'
Check ($probe.Text.Length -eq 0) 'ordinary messages do not flush pending lines'
$probe.Emit([LogType]::Exception)
Check ($probe.Text.Contains('prior buffered line')) 'native exception flushes pending lines'
Check ($probe.Text.Contains('FLOOR-NATIVE-ERROR floor=2 epoch=9 type=Exception count=1')) 'floor and epoch attached'
Check ($probe.Text.Contains('native stack')) 'native stack retained'
$probe.Emit([LogType]::Error)
$probe.Emit([LogType]::Assert)
Check ($probe.Count -eq 3) 'error and assert retained'
1..30 | ForEach-Object { $probe.Emit([LogType]::Exception) }
Check ($probe.Count -eq 16) 'per-load error cap'
Check (([regex]::Matches($probe.Text, 'FLOOR-NATIVE-ERROR')).Count -eq 16) 'no output after cap'
foreach ($mode in @('session', 'host', 'ready', 'writer')) {
    $probe = [FloorLogProbe]::new()
    switch ($mode) {
        session { $probe.Session($false) }
        host { $probe.Client($false) }
        ready { $probe.Loading($false) }
        writer { $probe.MissingWriter() }
    }
    $probe.Emit([LogType]::Exception)
    Check ($probe.Count -eq 0) "inactive capture: $mode"
    if ($mode -ne 'writer') {
        Check ($probe.Text.Contains('prior buffered line')) "exception flushes earlier buffered messages: $mode"
    }
}
$probe = [FloorLogProbe]::new()
$probe.CloseWriter()
$probe.Emit([LogType]::Exception)
Check ($probe.Count -eq 1) 'writer failure does not escape callback'
Check (-not $match.Value.Contains('LogBoth(')) 'no logging callback recursion'
$probe = [FloorLogProbe]::new()
$probe.FailNativeInvoke()
Check ($probe.RetryScheduled -and $probe.Count -eq 0) 'native invoke failure clears loading state without relying on the callback'
Check ($probe.UntilFlush -eq 1 -and $probe.Text -match '(?s)prior buffered line.*native-invoke-failed.*Explicit floor load failed: System.InvalidOperationException: injected native loader failure') 'native invoke catch flushes preceding lines and exception before the next tick'
Write-Host "FLOOR_LOADING_DIAGNOSTICS_PASS checks=$script:checks"
