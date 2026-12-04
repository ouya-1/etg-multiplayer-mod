#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$NegativeRevision = 'a638272f03dfae01e8caf0b533fca9e646b37a88',
    [int]$TimeoutMs = 120000
)
$ErrorActionPreference = 'Stop'
if ($TimeoutMs -le 0) { throw 'TimeoutMs must be positive' }
$source = if ($SourceDirectory) { [IO.Path]::GetFullPath($SourceDirectory) }
    else { [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)) }
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_NOT_FRESH' }
$ancestor = Get-Item -LiteralPath $tempRoot
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
foreach ($assembly in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $assembly) }
$generated = [Collections.Generic.List[string]]::new()
$resultLog = Join-Path $out 'result.log'
$exit = 1
$result = [ordered]@{
    issue = 1007; status = 'blocked'; sourceDirectory = $source; negativeRevision = $NegativeRevision
    fixture = (Join-Path $PSScriptRoot 'ExplosionTerminalGeometryTests.cs'); commands = @()
    candidate = $null; negative = $null
    boundary = 'Actual product observation/serialization/admission/decoder/replay/retirement slices. Unity/assets/audio/transport/pool are stubs; no native or pixel result.'
    cleanup = 'not-started'
}
function Write-Result([string]$text) {
    [IO.File]::AppendAllText($resultLog, $text + [Environment]::NewLine)
    [Console]::WriteLine($text)
}
function Invoke-Captured([string]$name, [string]$program, [string[]]$nativeArguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $program
    foreach ($argument in $nativeArguments) { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = $source
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    Write-Result "$name program=$program arguments=$($nativeArguments -join ' ') timeoutMs=$TimeoutMs"
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $stdout = $stderr = $null
    $timedOut = $false
    $exitCode = $null
    try {
        if (-not $process.Start()) { throw "$name process did not start" }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutMs)
        if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
        $exitCode = $process.ExitCode
    } finally {
        if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $out "$name.stdout.log"), $stdout.GetAwaiter().GetResult()) }
        if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $out "$name.stderr.log"), $stderr.GetAwaiter().GetResult()) }
        $process.Dispose()
    }
    $commandResult = [pscustomobject]@{ name = $name; program = $program; arguments = $nativeArguments
        timeoutMs = $TimeoutMs; exitCode = $exitCode; timedOut = $timedOut
        stdout = (Join-Path $out "$name.stdout.log"); stderr = (Join-Path $out "$name.stderr.log") }
    $result.commands += $commandResult
    Write-Result "$name exit=$exitCode timedOut=$timedOut"
    return $commandResult
}
function Get-Region([string]$text, [string]$beginMarker, [string]$endMarker) {
    $begin = $text.IndexOf($beginMarker, [StringComparison]::Ordinal)
    if ($begin -lt 0 -or $text.IndexOf($beginMarker, $begin + $beginMarker.Length, [StringComparison]::Ordinal) -ge 0) {
        throw "SLICE_START_MISSING_OR_DUPLICATED $beginMarker"
    }
    $end = $text.IndexOf($endMarker, $begin, [StringComparison]::Ordinal)
    if ($end -lt 0) { throw "SLICE_END_MISSING $endMarker" }
    Write-Result "Verbatim slice begin=$beginMarker end=$endMarker"
    return $text.Substring($begin, $end - $begin)
}
function Get-Constant([string]$text, [string]$name) {
    $matches = [regex]::Matches($text, '(?m)^\s*public const (?:byte|int|string) ' + [regex]::Escape($name) + ' = [^;]+;')
    if ($matches.Count -ne 1) { throw "CONSTANT_MISSING_OR_DUPLICATED $name" }
    return $matches[0].Value
}
function Write-Slice([hashtable]$texts, [string]$path) {
    $projectiles = $texts['EtgMultiplayerProjectiles.cs']
    $presentation = $texts['EtgMultiplayerProjectilePresentation.cs']
    $mod = $texts['EtgMultiplayerMod.cs']
    $regions = @(
        (Get-Region $projectiles '        private sealed class NetworkProjectile' '        private void InstallProjectileHooks('),
        (Get-Region $projectiles '        private static void ObserveRemoteProjectileAirDeath(' '        private void RetireHostProjectileAfterNativeDeath('),
        (Get-ExplosionMember $projectiles 'RemoveHostProjectile'),
        (Get-Region $projectiles '        private void HandleProjectileRemove(' '        private void RememberLateCreateProjectile('),
        (Get-Region $presentation '        private sealed class RemoteProjectilePresentation' '        private void StartRemoteProjectilePresentation('),
        (Get-Region $presentation '        private void StopRemoteProjectilePresentation(' '        private void ClearRemoteProjectilePresentation('),
        (Get-Constant $mod 'PluginVersion')
    )
    if ($texts.ContainsKey('EtgMultiplayerPacketValidation.cs')) {
        $regions += Get-ExplosionMember $texts['EtgMultiplayerPacketValidation.cs'] 'IsCompleteProjectileRemoveRange'
    }
    $admission = Get-Region $mod '        private static bool IsCompletePacket(byte[] data)' '            switch (data[4])'
    $removeCase = Get-Region $mod '                case MsgProjectileRemove:' '                case MsgPlayerShots:'
    $regions += $admission + "switch (data[4]) {`n" + $removeCase + "default: return false; }`n}`n"
    $revision = Get-Constant $texts['EtgMultiplayerProtocol.cs'] 'Revision'
    $compatibility = Get-Constant $texts['EtgMultiplayerProtocol.cs'] 'CompatibilityRevision'
    $generated.Add($path)
    [IO.File]::WriteAllText($path,
        "using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($regions -join "`n") + "`n} public static class WireProtocol {`n$revision`n$compatibility`n} }`n",
        [Text.UTF8Encoding]::new($false))
}
function Get-ExplosionMember([string]$text, [string]$name) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $nodes = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($nodes.Count -ne 1) { throw "Missing explosion member $name" }
    $nodes[0].ToFullString()
}
try {
    Write-Result "EXPLOSION1007 source=$source output=$out negative=$NegativeRevision"
    Write-Result $result.boundary
    $candidateTexts = @{}
    $negativeTexts = @{}
    $git = (Get-Command git -CommandType Application -TotalCount 1).Source
    foreach ($file in @('EtgMultiplayerProjectiles.cs', 'EtgMultiplayerProjectilePresentation.cs',
        'EtgMultiplayerMod.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerProjectileWire.cs')) {
        $candidateTexts[$file] = [IO.File]::ReadAllText((Join-Path $source "src/$file"))
        $original = Invoke-Captured "negative-source-$file" $git @('-C', $source, 'show', "${NegativeRevision}:src/$file")
        $generated.Add($original.stdout)
        if ($original.timedOut -or $original.exitCode -ne 0) { throw "NEGATIVE_SOURCE_BLOCKED $file" }
        $negativeTexts[$file] = [IO.File]::ReadAllText($original.stdout)
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $candidateTexts['EtgMultiplayerPacketValidation.cs'] = [IO.File]::ReadAllText((Join-Path $source 'src/EtgMultiplayerPacketValidation.cs'))
    $compiler = Join-Path $framework 'csc.exe'
    $common = @('-nologo', '-noconfig', '-langversion:5', '-codepage:65001', '-utf8output', '-target:exe',
        '-main:EtgMultiplayer.ExplosionTerminalGeometryTests', "-r:$(Join-Path $framework 'System.dll')", "-r:$(Join-Path $framework 'System.Core.dll')")
    foreach ($control in @('candidate', 'negative')) {
        $texts = if ($control -eq 'candidate') { $candidateTexts } else { $negativeTexts }
        $slice = Join-Path $out "$control-slice.cs"
        Write-Slice $texts $slice
        $wire = Join-Path $out "$control-wire.cs"
        $generated.Add($wire)
        [IO.File]::WriteAllText($wire, $texts['EtgMultiplayerProjectileWire.cs'], [Text.UTF8Encoding]::new($false))
        $exe = Join-Path $out "$control.exe"
        $generated.Add($exe)
        $compile = Invoke-Captured "$control-compile" $compiler ($common + @("-out:$exe", $slice, $wire, $result.fixture))
        if ($compile.timedOut -or $compile.exitCode -ne 0) { throw "$control COMPILE_BLOCKED; not negative behavior evidence" }
        $test = Invoke-Captured "$control-test" $exe @()
        $result[$control] = $test
        if ($test.timedOut) { throw "$control TEST_TIMEOUT" }
        $raw = [IO.File]::ReadAllText($test.stdout)
        if ($raw -notmatch 'EXPLOSION1007 SUMMARY cases=17 checks=\d+ failures=\d+ errors=0') { throw "$control INCOMPLETE_OR_CRASHED" }
        if ($control -eq 'candidate') {
            if ($test.exitCode -ne 0 -or $raw -notmatch 'failures=0 errors=0') { throw 'CANDIDATE_TEST_FAILED' }
        } else {
            if ($test.exitCode -eq 0) { throw 'NEGATIVE_UNEXPECTED_PASS' }
            foreach ($failure in @(
                'body emits 44B explosion fact',
                'body uses authoritative explosion position',
                'body selects native debris overload',
                'wall rotates by explosion normal',
                'air uses authoritative explosion position',
                'suppressed-wall emits 44B explosion fact',
                'diagonal rotates by explosion normal',
                'bounce-body selects native debris overload',
                'boundary rejects single 44B without explosion bit',
                'disabled explosion emits no explosion fact',
                'arm B sends exact 28B collision without overflow'
            )) {
                if (-not $raw.Contains("FAIL $failure")) { throw "NEGATIVE_REQUIRED_FAILURE_MISSING $failure" }
            }
        }
    }
    $result.status = 'passed'
    $exit = 0
    Write-Result 'EXPLOSION1007 PASS candidate + actual a638 baseline negative; offline scope only'
} catch {
    $result.status = if ($null -ne $result.candidate -and $result.candidate.exitCode -ne 0) { 'failed' } else { 'blocked' }
    $result.error = "$_"
    Write-Result "EXPLOSION1007 $($result.status): $_"
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            if ([IO.Path]::GetDirectoryName($path) -ne $out) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
            if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_MISMATCH' }
            Remove-Item -LiteralPath $path -Confirm:$false
        }
        $result.cleanup = 'removed generated slices, exes and duplicate source; retained result and raw compile/test logs'
        Write-Result "EXPLOSION1007 cleanup $($result.cleanup)"
    } catch {
        $exit = 1
        $result.status = 'blocked'
        $result.cleanup = "blocked: $_"
        Write-Result "EXPLOSION1007 cleanup BLOCKED: $_"
    }
    [IO.File]::WriteAllText((Join-Path $out 'result.json'), ($result | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
}
exit $exit
