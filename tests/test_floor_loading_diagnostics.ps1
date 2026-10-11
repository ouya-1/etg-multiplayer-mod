$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerFloors.cs'))
$match = [regex]::Match($source,
    '(?s)        private void CaptureNativeFloorError\(.*?(?=\r?\n        private void TickExplicitFloor)')
if (-not $match.Success) { throw 'Native floor error callback not found' }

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
    public FloorLogProbe() { fileLog = new StreamWriter(bytes); fileLog.AutoFlush = true; }
    public void Emit(LogType type) { CaptureNativeFloorError("native failure", "native stack", type); }
    public int Count { get { return clientNativeLoadErrors; } }
    public string Text { get { return System.Text.Encoding.UTF8.GetString(bytes.ToArray()); } }
    public void Session(bool value) { sessionStarted = value; }
    public void Client(bool value) { IsClient = value; }
    public void Loading(bool value) { clientLoadingFloor = value ? new Floor() : null; }
    public void MissingWriter() { fileLog = null; }
    public void CloseWriter() { fileLog.Dispose(); }
$($match.Value)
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
$probe.Emit([LogType]::Exception)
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
}
$probe = [FloorLogProbe]::new()
$probe.CloseWriter()
$probe.Emit([LogType]::Exception)
Check ($probe.Count -eq 1) 'writer failure does not escape callback'
Check (-not $match.Value.Contains('LogBoth(')) 'no logging callback recursion'
Write-Host "FLOOR_LOADING_DIAGNOSTICS_PASS checks=$script:checks"
