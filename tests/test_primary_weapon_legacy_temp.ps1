param(
    [Parameter(Mandatory)][string]$CandidateRoot,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$CoreDirectory
)
$ErrorActionPreference = 'Stop'
$CandidateRoot = (Resolve-Path -LiteralPath $CandidateRoot).Path
$CoreDirectory = (Resolve-Path -LiteralPath $CoreDirectory).Path
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne $temp -or (Test-Path -LiteralPath $out)) { throw 'Fresh direct TEMP output required' }
$ancestor = Get-Item -LiteralPath $temp
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestry' }
    $ancestor = $ancestor.Parent
}
Write-Output "LEGACY868 output=$out"
$null = New-Item -ItemType Directory -Path $out
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$owner = (Get-Acl -LiteralPath $out).Owner
if ($owner -ne $identity.Name -and $owner -ne $identity.User.Value) { throw 'Unexpected output owner' }
$generated = [Collections.Generic.List[string]]::new()
$records = [Collections.Generic.List[object]]::new()
$utf8 = [Text.UTF8Encoding]::new($false)
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $csc
$code = 1
$cleanup = 'not-run'
function Read-Input([string]$name) {
    $path = Join-Path $CandidateRoot "src/$name"
    if (-not (Test-Path -LiteralPath $path)) { $path = Join-Path $CandidateRoot "tests/$name" }
    return [IO.File]::ReadAllText($path)
}
function Region([string]$text, [string]$start, [string]$end) {
    $first = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($first -lt 0) { throw "Missing original region: $start" }
    $last = $text.IndexOf($end, $first, [StringComparison]::Ordinal)
    if ($last -lt 0) { throw "Missing original end: $end" }
    return $text.Substring($first, $last - $first)
}
function Run-Child([string]$name, [string]$program, [string[]]$arguments) {
    $si = [Diagnostics.ProcessStartInfo]::new()
    $si.FileName = $program; $si.WorkingDirectory = $out
    $si.UseShellExecute = $false; $si.CreateNoWindow = $true
    $si.RedirectStandardOutput = $si.RedirectStandardError = $true
    $si.StandardOutputEncoding = $si.StandardErrorEncoding = [Text.Encoding]::UTF8
    foreach ($arg in $arguments) { $si.ArgumentList.Add($arg) }
    $p = [Diagnostics.Process]::new(); $p.StartInfo = $si
    $null = $p.Start()
    $stdout = $p.StandardOutput.ReadToEndAsync(); $stderr = $p.StandardError.ReadToEndAsync()
    $timedOut = -not $p.WaitForExit(30000)
    if ($timedOut) { $p.Kill($true); $p.WaitForExit() }
    $record = [ordered]@{ name = $name; program = $program; arguments = $arguments; timeoutMs = 30000; exit = $p.ExitCode; timedOut = $timedOut }
    [IO.File]::WriteAllText((Join-Path $out "$name.stdout.log"), $stdout.GetAwaiter().GetResult(), $utf8)
    [IO.File]::WriteAllText((Join-Path $out "$name.stderr.log"), $stderr.GetAwaiter().GetResult(), $utf8)
    $p.Dispose(); $records.Add($record)
    [Console]::WriteLine("$name exit=$($record.exit) timedOut=$timedOut")
    return $record
}
try {
    # Use the original extraction statements verbatim, excluding only their output write.
    # Do not invoke original wrapper snapshots/hashes/mutations/obsolete protocol pin.
    $haspos = Read-Input 'test_haspos_availability.ps1'
    $hasposExtract = Region $haspos 'function Extract-Method(' '$methodsPath = Join-Path $run'
    $session = Read-Input 'EtgMultiplayerSession.cs'
    $mod = Read-Input 'EtgMultiplayerMod.cs'
    $exits = Read-Input 'EtgMultiplayerExits.cs'
    $protocol = Read-Input 'EtgMultiplayerProtocol.cs'
    $Stage = 'fixed'
    # Return the original extraction's product pieces from its local scriptblock scope.
    $hasposPieces = & ([scriptblock]::Create($hasposExtract + "`nreturn (`$pieces -join [Environment]::NewLine)"))
    $hasposSource = Join-Path $out 'HasPosMethods.cs'
    [IO.File]::WriteAllText($hasposSource, $hasposPieces, $utf8); $generated.Add($hasposSource)
    $hasposFiles = @($hasposSource) + @('EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs','EtgMultiplayerSampleHistory.cs','EtgMultiplayerRoomFootprintWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerPlayout.cs' | ForEach-Object { Join-Path $CandidateRoot "src/$_" }) + @((Join-Path $CandidateRoot 'tests/HasPosAvailabilityTests.cs'))
    $roomsWrapper = Read-Input 'test_room_admission.ps1'
    $roomExtract = Region $roomsWrapper 'function Extract-Method(' '$extracted = Join-Path $run'
    $roomPieces = & ([scriptblock]::Create($roomExtract + "`nreturn (`$pieces -join [Environment]::NewLine)"))
    $roomSource = Join-Path $out 'RoomMethods.cs'
    [IO.File]::WriteAllText($roomSource, $roomPieces, $utf8); $generated.Add($roomSource)
    $roomFiles = @($roomSource) + @('EtgMultiplayerRoomAdmission.cs','EtgMultiplayerRoomFootprintWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerRoomMusic.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs','EtgMultiplayerSampleHistory.cs','EtgMultiplayerPlayout.cs' | ForEach-Object { Join-Path $CandidateRoot "src/$_" }) + @('RoomAdmissionTests.cs','RoomAdmissionIntegrationTests.cs','RoomEntryScopeTests.cs' | ForEach-Object { Join-Path $CandidateRoot "tests/$_" })
    if (Test-Path -LiteralPath (Join-Path $CandidateRoot 'src/EtgMultiplayerRoomEntryScope.cs')) { $roomFiles += Join-Path $CandidateRoot 'src/EtgMultiplayerRoomEntryScope.cs' }
    if (Test-Path -LiteralPath (Join-Path $CandidateRoot 'src/RoomEntrySealRules.cs')) { $roomFiles += Join-Path $CandidateRoot 'src/RoomEntrySealRules.cs' }
    foreach ($dll in Get-ChildItem -LiteralPath $CoreDirectory -Filter '*.dll' -File) {
        $copy = Join-Path $out $dll.Name; Copy-Item -LiteralPath $dll.FullName -Destination $copy; $generated.Add($copy)
    }
    $harmony = Join-Path $CoreDirectory '0Harmony.dll'
    foreach ($suite in @('haspos','room')) {
        $exe = Join-Path $out "$suite.exe"; $generated.Add($exe)
        $args = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5',"-out:$exe","-r:$framework/System.dll","-r:$framework/System.Core.dll","-r:$harmony")
        $args += if ($suite -eq 'haspos') { @('-define:POSE_COUNTERS,POSE_AVAILABILITY_FIX') + $hasposFiles } else { $roomFiles }
        $compiled = Run-Child "$suite-compile" $csc $args
        if ($compiled.timedOut -or $compiled.exit -ne 0) { continue }
        $runArgs = if ($suite -eq 'haspos') { @($out) } else { @() }
        $null = Run-Child "$suite-run" $exe $runArgs
    }
    $passed = @($records | Where-Object { $_.exit -ne 0 -or $_.timedOut }).Count -eq 0 -and $records.Count -eq 4
    if ($passed) { $code = 0 }
} catch {
    [IO.File]::WriteAllText((Join-Path $out 'adapter-error.log'), $_.ToString(), $utf8)
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cleanup reparse ancestor' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Cleanup owner changed' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or ($_.CommandLine -and $_.CommandLine.Contains($out))) })
        if ($consumers.Count) { throw 'Cleanup live output consumer' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            if ([IO.Path]::GetDirectoryName($path) -ne $out -or ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Cleanup generated path ownership mismatch' }
        }
        foreach ($path in $generated) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Confirm:$false } }
        $cleanup = 'Generated slices/executables/copied core DLLs removed; raw and CSV retained'
    } catch { $cleanup = 'blocked: ' + $_.ToString(); $code = 1 }
    [IO.File]::WriteAllText((Join-Path $out 'result.json'), ([ordered]@{ result = $code; candidate = $CandidateRoot; commands = @($records); cleanup = $cleanup; scope = 'Original full CLR fixtures and original extraction statements; no wrapper hash, mutation or obsolete protocol pin execution; not native/floor completion' } | ConvertTo-Json -Depth 8), $utf8)
    Write-Output "LEGACY868 result=$code cleanup=$cleanup"
}
exit $code
