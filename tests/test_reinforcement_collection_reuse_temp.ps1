#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$OriginalRef = '3628b5ed',
    [ValidateSet('reuse', 'oldwireonly')][string]$Mode = 'reuse'
)
$ErrorActionPreference = 'Stop'
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
if (-not [Environment]::Is64BitProcess -or $PSVersionTable.PSVersion.Major -lt 7 -or
    -not [string]::Equals((Get-Process -Id $PID).Path, $pwsh, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use the specified PowerShell 7 executable with -NoProfile -NonInteractive.'
}
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$outputParent = [IO.Path]::GetDirectoryName($OutputDirectory).TrimEnd('\')
if (-not [string]::Equals($outputParent, $tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetFileName($OutputDirectory) -notlike 'etgm-reinforcement884-*') {
    throw 'OutputDirectory must be a fresh direct TEMP child named etgm-reinforcement884-*.'
}
$null = Get-Item -LiteralPath $SourceRoot
$null = Get-Item -LiteralPath $tempRoot
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
$scratch = Join-Path $OutputDirectory 'generated'
$null = New-Item -ItemType Directory -Path $scratch
$owner = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$utf8 = [Text.UTF8Encoding]::new($false)
$generated = [Collections.Generic.List[string]]::new()
$rows = [Collections.Generic.List[object]]::new()
$watch = [Diagnostics.Stopwatch]::StartNew()
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sourcePaths = @('src/EtgMultiplayerReinforcementVfx.cs', 'src/EtgMultiplayerReinforcementVfxWire.cs', 'src/EtgMultiplayerProtocol.cs')
$testPaths = @('tests/ReinforcementCollectionReuseTests.cs', 'tests/ReinforcementVfxWireTests.cs')
$result = [ordered]@{
    issue = 884; status = 'blocked'; sourceRoot = $SourceRoot; outputDirectory = $OutputDirectory
    candidateRef = $null; originalRef = $OriginalRef; originalCommit = $null
    sourceFields = $sourcePaths; testFields = $testPaths
    methods = @('TickReinforcementVfx', 'ApplyReinforcementVfx', 'ClearReinforcementVfx', 'HandleReinforcementVfx', 'ReinforcementAudioDisposition', 'ReinforcementAudioName')
    oldWireMode = $Mode; oldWrapperInvoked = $false
    oldWireBoundary = 'Whole unchanged ReinforcementVfxWireTests.cs.Run: all 294 checks; actual full reinforcement wire and actual WireProtocol class, no old wrapper hash gate.'
    childTimeoutMs = 30000; outerTimeoutMs = 180000; compiler = $compiler; languageVersion = 5; noConfig = $true
    modelBoundaries = @('ordinary single main thread only', 'Unity/tk2d/native room/resources/transport/peer RTT are explicit fakes',
        'Unity clock is fake; Environment.TickCount remains actual', 'no handwritten core business',
        'no native/Steam/pixel/network acceptance', 'only four exact hot collection constructor types checked by IL',
        'no GC measurement or zero-allocation claim', 'cleanup calls actual Clear; other network/floor callers not compiled')
    cleanup = 'NOT_ATTEMPTED'; cleanupScope = @(); cleanupBlockers = @(); cases = @(); error = $null
}
function Invoke-Child([string]$File, [string[]]$Arguments, [string]$LogName) {
    $remaining = 180000 - $watch.ElapsedMilliseconds
    if ($remaining -le 0) { throw 'Outer 180000ms budget exhausted.' }
    $timeout = [int][Math]::Min(30000, $remaining)
    $stdout = Join-Path $OutputDirectory ($LogName + '.stdout.log')
    $stderr = Join-Path $OutputDirectory ($LogName + '.stderr.log')
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $File; $start.WorkingDirectory = $SourceRoot
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = $utf8; $start.StandardErrorEncoding = $utf8
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $null = $process.Start()
    $outTask = $process.StandardOutput.ReadToEndAsync(); $errTask = $process.StandardError.ReadToEndAsync()
    $timedOut = -not $process.WaitForExit($timeout)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    $outText = $outTask.GetAwaiter().GetResult(); $errText = $errTask.GetAwaiter().GetResult()
    [IO.File]::WriteAllText($stdout, $outText, $utf8); [IO.File]::WriteAllText($stderr, $errText, $utf8)
    $exitCode = $process.ExitCode; $process.Dispose()
    return [pscustomobject]@{ file = $File; arguments = $Arguments; exit = $exitCode; timedOut = $timedOut
        timeoutMs = $timeout; stdout = $stdout; stderr = $stderr; text = $outText; errorText = $errText }
}
function Write-Generated([string]$Name, [string]$Text) {
    $path = Join-Path $scratch $Name
    [IO.File]::WriteAllText($path, $Text, $utf8)
    $generated.Add($path)
    return $path
}
# Brace-balanced, lexical extraction: comments, strings and chars cannot truncate
# the actual complete method/class. No method body is patched or reimplemented.
function Get-CSharpBlock([string]$Text, [string]$Pattern) {
    $matches = [regex]::Matches($Text, $Pattern, [Text.RegularExpressions.RegexOptions]::Multiline)
    if ($matches.Count -ne 1) { throw "Expected one complete source block: $Pattern" }
    $begin = $matches[0].Index
    $open = $Text.IndexOf('{', $begin)
    if ($open -lt 0) { throw 'Missing source block brace.' }
    $depth = 0; $state = 'code'
    for ($at = $open; $at -lt $Text.Length; $at++) {
        $c = $Text[$at]; $next = if ($at + 1 -lt $Text.Length) { $Text[$at + 1] } else { [char]0 }
        if ($state -eq 'line') { if ($c -eq "`n") { $state = 'code' }; continue }
        if ($state -eq 'comment') { if ($c -eq '*' -and $next -eq '/') { $at++; $state = 'code' }; continue }
        if ($state -eq 'verbatim') {
            if ($c -eq '"') { if ($next -eq '"') { $at++ } else { $state = 'code' } }; continue
        }
        if ($state -eq 'string' -or $state -eq 'char') {
            if ($c -eq '\') { $at++; continue }
            if (($state -eq 'string' -and $c -eq '"') -or ($state -eq 'char' -and $c -eq "'")) { $state = 'code' }
            continue
        }
        if ($c -eq '/' -and $next -eq '/') { $at++; $state = 'line'; continue }
        if ($c -eq '/' -and $next -eq '*') { $at++; $state = 'comment'; continue }
        if ($c -eq '@' -and $next -eq '"') { $at++; $state = 'verbatim'; continue }
        if ($c -eq '"') { $state = 'string'; continue }
        if ($c -eq "'") { $state = 'char'; continue }
        if ($c -eq '{') { $depth++ }
        if ($c -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($begin, $at + 1 - $begin) }
        }
    }
    throw 'Unclosed actual source block.'
}
function Get-ProductSlice([string]$Text) {
    $class = [regex]::Match($Text, '(?m)^    public partial class EtgMultiplayerPlugin\s*\r?\n    \{')
    $install = [regex]::Match($Text, '(?m)^        private void InstallReinforcementVfx\(')
    if (-not $class.Success -or -not $install.Success) { throw 'Missing actual plugin field boundaries.' }
    $fieldsBegin = $Text.IndexOf('{', $class.Index) + 1
    $fields = $Text.Substring($fieldsBegin, $install.Index - $fieldsBegin)
    $methods = foreach ($name in $result.methods) {
        Get-CSharpBlock $Text ('^        private (?:static )?\w+ ' + [regex]::Escape($name) + '\(')
    }
    return "using System;`nusing System.Collections.Generic;`nusing Dungeonator;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        $fields + ($methods -join "`n") + "`n} }`n"
}
function Remove-OwnedGenerated {
    # Only this invocation's enumerated scratch inputs/executables, never source,
    # logs, results, local/, real DLLs, or another test's tree. Check all before deleting.
    $root = [IO.Path]::GetFullPath($scratch).TrimEnd('\')
    if ([IO.Path]::GetDirectoryName($root) -cne $OutputDirectory -or [IO.Path]::GetFileName($root) -cne 'generated') {
        throw 'Cleanup scratch absolute boundary mismatch.'
    }
    $targets = $generated.ToArray() + @($root)
    foreach ($path in $targets) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $item = Get-Item -LiteralPath $path -Force
        if ($item.FullName -cne [IO.Path]::GetFullPath($path)) { throw 'Cleanup exact absolute path mismatch.' }
        if ($item.FullName -cne $root -and $item.DirectoryName -cne $root) { throw 'Cleanup outside owned scratch.' }
        for ($ancestor = $item; $null -ne $ancestor; $ancestor = if ($ancestor.PSIsContainer) { $ancestor.Parent } else { $ancestor.Directory }) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cleanup reparse path/ancestor.' }
        }
        if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Cleanup owner mismatch.' }
    }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ProcessId -ne $PID -and
        (($_.ExecutablePath -and ($_.ExecutablePath.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase))) -or
         ($_.CommandLine -and $_.CommandLine.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0))
    })
    if ($consumers.Count -ne 0) { throw 'Cleanup has live scratch consumer (own PID excluded).' }
    $known = $generated.ToArray()
    foreach ($entry in @(Get-ChildItem -LiteralPath $root -Force)) {
        if ($entry.FullName -cnotin $known -or $entry.PSIsContainer) { throw 'Cleanup unknown generated item; retained.' }
    }
    foreach ($path in $generated) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Confirm:$false }
    }
    Remove-Item -LiteralPath $root -Confirm:$false
    $result.cleanupScope = $generated.ToArray() + @($root)
    $result.cleanup = 'REMOVED_OWNED_GENERATED_SOURCE_AND_EXE; raw logs/result retained'
}
try {
    $candidate = Invoke-Child 'git.exe' @('-C', $SourceRoot, 'rev-parse', 'HEAD') 'candidate-ref'
    $original = Invoke-Child 'git.exe' @('-C', $SourceRoot, 'rev-parse', ($OriginalRef + '^{commit}')) 'original-ref'
    if ($candidate.exit -ne 0 -or $original.exit -ne 0 -or $candidate.timedOut -or $original.timedOut) { throw 'Git reference resolution failed.' }
    $result.candidateRef = $candidate.text.Trim(); $result.originalCommit = $original.text.Trim()
    $fixture = [IO.File]::ReadAllText((Join-Path $SourceRoot $testPaths[0]))
    $oldFixture = [IO.File]::ReadAllText((Join-Path $SourceRoot $testPaths[1]))
    foreach ($label in @('current', 'original')) {
        $row = [ordered]@{ label = $label; status = 'blocked'; ref = if ($label -eq 'current') { $result.candidateRef } else { $result.originalCommit }
            sourceRoot = $SourceRoot; sourceFields = $sourcePaths; testFields = $testPaths; compile = $null; run = $null
            expectedCompileExit = 0; expectedRunExit = if ($label -eq 'original' -and $Mode -eq 'reuse') { 1 } else { 0 } }
        $rows.Add($row)
        $texts = @{}
        foreach ($relative in $sourcePaths) {
            if ($label -eq 'current') { $texts[$relative] = [IO.File]::ReadAllText((Join-Path $SourceRoot $relative)) }
            else {
                $show = Invoke-Child 'git.exe' @('-C', $SourceRoot, 'show', ($result.originalCommit + ':' + $relative)) ($label + '-' + [IO.Path]::GetFileNameWithoutExtension($relative))
                if ($show.exit -ne 0 -or $show.timedOut) { throw "Git original source read failed: $relative" }
                $texts[$relative] = $show.text
            }
        }
        $product = Write-Generated ($label + '-product.cs') (Get-ProductSlice $texts[$sourcePaths[0]])
        $wire = Write-Generated ($label + '-wire.cs') $texts[$sourcePaths[1]]
        $writer = Join-Path $SourceRoot 'src/EtgMultiplayerProjectileWire.cs'
        $protocolClass = Get-CSharpBlock $texts[$sourcePaths[2]] '^    public static class WireProtocol\s*$'
        $protocol = Write-Generated ($label + '-protocol.cs') ("using System;`nusing System.Text;`nnamespace EtgMultiplayer {`n" + $protocolClass + "`n}`n")
        $test = Write-Generated ($label + '-fixture.cs') $fixture
        $oldTest = Write-Generated ($label + '-old-wire-tests.cs') $oldFixture
        $cadence = Join-Path $SourceRoot 'src/EtgMultiplayerIdleBroadcastCadence.cs'
        $extraSources = @(if ($label -eq 'current' -and (Test-Path -LiteralPath $cadence -PathType Leaf)) { $cadence })
        $exe = Join-Path $scratch ($label + '.exe'); $generated.Add($exe)
        $compile = Invoke-Child $compiler (@('-nologo', '-noconfig', '-utf8output', '-langversion:5', '-optimize+',
            '-r:System.dll', '-r:System.Core.dll', '-main:ReinforcementCollectionReuseTests', ('-out:' + $exe),
            $product, $wire, $writer, $protocol, $test, $oldTest) + $extraSources) ($label + '-compile')
        $row.compile = $compile
        if ($compile.timedOut) { throw "$label compile timeout." }
        if ($compile.exit -ne 0) { $row.status = 'failed'; throw "$label compile failed; negative control must compile successfully." }
        $runArgs = if ($Mode -eq 'oldwireonly') { @('oldwireonly') } else { @() }
        $run = Invoke-Child $exe $runArgs ($label + '-run'); $row.run = $run
        if ($run.timedOut) { throw "$label run timeout." }
        $lines = @($run.text -split '\r?\n' | Where-Object { $_ -ne '' })
        $oldPass = $lines -ccontains 'REINFORCEMENT-VFX-WIRE PASS checks=294 nativeNetworkExecution=False'
        $behaviorPass = $lines -ccontains 'REINFORCEMENT-COLLECTION LOCAL-BEHAVIOR PASS ordinarySingleMainThread=True'
        $expected = if ($Mode -eq 'oldwireonly') {
            $run.exit -eq 0 -and $oldPass -and $lines.Count -eq 1
        } elseif ($label -eq 'original') {
            $run.exit -eq 1 -and $oldPass -and $behaviorPass -and $lines.Count -eq 3 -and
                $lines[-1] -ceq 'FAIL MISSING_REUSE: reinforcementSnapshotRecords'
        } else {
            $run.exit -eq 0 -and $oldPass -and $behaviorPass -and $lines.Count -eq 3 -and
                $lines[-1] -cmatch '^REINFORCEMENT-COLLECTION-REUSE PASS checks=\d+ nativeNetworkExecution=False measuredGC=False$'
        }
        if (-not $expected) { $row.status = 'failed'; throw "$label unexpected run result; inspect raw logs (arbitrary baseline failure is not a pass)." }
        $row.status = 'passed'
        # Child raw logs remain verbatim, text is not duplicated in result.json.
        $row.compile = $compile | Select-Object file, arguments, exit, timedOut, timeoutMs, stdout, stderr
        $row.run = $run | Select-Object file, arguments, exit, timedOut, timeoutMs, stdout, stderr
    }
    if ($watch.ElapsedMilliseconds -gt 180000) { throw 'Outer 180000ms budget exceeded.' }
    $result.status = 'passed'
} catch {
    $result.error = $_.Exception.Message
    if (@($rows | Where-Object { $_.status -eq 'failed' }).Count) { $result.status = 'failed' }
} finally {
    try { Remove-OwnedGenerated } catch {
        $result.cleanup = 'BLOCKED; generated scratch retained'; $result.cleanupBlockers = @($_.Exception.Message)
        if ($result.status -eq 'passed') { $result.status = 'blocked' }
    }
    $result.cases = $rows.ToArray(); $result.elapsedMs = $watch.ElapsedMilliseconds
    [IO.File]::WriteAllText((Join-Path $OutputDirectory 'result.json'), ($result | ConvertTo-Json -Depth 12), $utf8)
    $result | ConvertTo-Json -Depth 12
}
if ($result.status -eq 'passed') { exit 0 }
exit 1
