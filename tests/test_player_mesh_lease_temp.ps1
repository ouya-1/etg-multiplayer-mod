#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$NegativeRevision = '56237532613a6b5cea115d71a1313ed554dfc395',
    [string]$DeliveryNegativeRevision = '',
    [int]$TimeoutMs = 120000
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if ($TimeoutMs -le 0) { throw 'TimeoutMs must be positive' }
if ($DeliveryNegativeRevision) { $NegativeRevision = $DeliveryNegativeRevision }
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
Write-Output "BEAM987 output=$out (fresh TEMP child; result and raw logs retained, generated slices/exes removed)"
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = [Collections.Generic.List[string]]::new()
$resultLog = Join-Path $out 'result.log'
$exit = 1
$result = [ordered]@{
    issue = 987; preservedIssue = 849; status = 'blocked'; sourceDirectory = $source; negativeRevision = $NegativeRevision
    fixture = (Join-Path $PSScriptRoot 'PlayerMeshLeaseTests.cs'); commands = @()
    candidate = $null; negative = $null
    boundary = 'Real product slices with Unity/asset/arrival/SDK/visual stubs; no native gun/Steam/pixels'
    cleanup = 'not-started'
}
function Write-Result([string]$text) {
    [IO.File]::AppendAllText($resultLog, $text + [Environment]::NewLine)
    [Console]::WriteLine($text)
}
function Invoke-Captured([string]$name, [string]$program, [string[]]$nativeArguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $program
    $start.Arguments = (($nativeArguments | ForEach-Object { '"' + $_ + '"' }) -join ' ')
    $start.WorkingDirectory = $source
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    Write-Result "$name command=$program $($start.Arguments) timeoutMs=$TimeoutMs"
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
    $receipt = [pscustomobject]@{ name = $name; program = $program; arguments = $nativeArguments
        timeoutMs = $TimeoutMs; exitCode = $exitCode; timedOut = $timedOut
        stdout = (Join-Path $out "$name.stdout.log"); stderr = (Join-Path $out "$name.stderr.log") }
    $result.commands += $receipt
    Write-Result "$name exit=$exitCode timedOut=$timedOut"
    return $receipt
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
function Write-MeshSlice([string]$text, [string]$path, [bool]$ownerLease) {
    # Contiguous regions include actual declarations, Capture registration, Read geometry,
    # packet/signature, discovery, receiver reassembly, full Service and full Tick/End/TTL.
    # Omitted native hooks/visual/asset resolver and unrelated relay/clear/reuse have explicit fixture stubs.
    $endMarker = if ($ownerLease) { '        private bool HandlePlayerMeshEnds(' } else { '        private void HandlePlayerMeshEnds(' }
    $regions = @(
        (Get-Region $text '        private const byte MsgPlayerMesh = ' '        private void InstallPlayerMeshHooks('),
        (Get-Region $text '        private static void WriteMeshShort(' '        private tk2dBaseSprite ResolvePlayerMeshSprite('),
        $(if ($text.Contains('private sealed class UnityGenericBeamRenderSink')) {
            (Get-Region $text '        private static bool ValidQuadPattern(' '        private sealed class GenericBeamVisualHandle') + "`n" +
            (Get-Region $text '        private CompatBeamMeshReceiver EnsureGenericBeamReceiver(' '        private void ApplyPlayerMeshVisual(')
        } else { Get-Region $text '        private static bool ValidQuadPattern(' '        private void ApplyPlayerMeshVisual(' }),
        (Get-Region $text '        private void ForgetLocalPlayerMesh(' '        private void ForgetReusedPlayerMeshes('),
        (Get-Region $text $endMarker '        private void ClearPlayerMeshState(')
    )
    $generated.Add($path)
    [IO.File]::WriteAllText($path, "using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($regions -join "`n") + "`n} }`n", [Text.UTF8Encoding]::new($false))
}
function Write-OwnerSlice([string]$text, [string]$path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
    })
    $members = [Collections.Generic.List[string]]::new()
    foreach ($name in @('PlayerShotOwnerLease', 'playerShotOwners', 'playerShotLifetime', 'PlayerShotPeer',
        'PlayerShotOwnerContextCurrent', 'PlayerShotOwnerCurrent', 'TryPlayerShotOwner',
        'RetirePlayerShotOwner', 'DestroyPlayerShotVisual')) {
        $selected = @($nodes | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -contains $name
            } else { $_.Identifier.ValueText -eq $name }
        })
        if ($selected.Count -eq 0) { throw "OWNER_MEMBER_MISSING $name" }
        foreach ($node in $selected) { $members.Add($node.ToFullString()) }
    }
    $generated.Add($path)
    [IO.File]::WriteAllText($path, "using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nusing PeerHandle = System.Int32;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($members -join "`n") + "`n} }`n", [Text.UTF8Encoding]::new($false))
}
try {
    Write-Result "BEAM987 candidate source=$source fixture=$($result.fixture) negative actual git source=$NegativeRevision"
    Write-Result $result.boundary
    $candidateText = [IO.File]::ReadAllText((Join-Path $source 'src/EtgMultiplayerPlayerMeshes.cs'))
    # Obtain the actual unmodified original product from Git, not a mutation or a
    # reimplemented negative algorithm. Use the SAME fixture and ALL its assertions.
    $git = (Get-Command git -CommandType Application -TotalCount 1).Source
    $original = Invoke-Captured 'negative-source' $git @('-C', $source, 'show', "${NegativeRevision}:src/EtgMultiplayerPlayerMeshes.cs")
    if ($original.timedOut -or $original.exitCode -ne 0) { throw 'NEGATIVE_SOURCE_BLOCKED' }
    $negativeText = [IO.File]::ReadAllText($original.stdout)
    $candidateSlice = Join-Path $out 'CandidateMeshSlice.cs'
    $negativeSlice = Join-Path $out 'OriginalMeshSlice.cs'
    $candidateOwnerLease = $candidateText.Contains('private bool HandlePlayerMeshEnds(byte[] packet, out PlayerShotOwnerLease lease)')
    $negativeOwnerLease = $negativeText.Contains('private bool HandlePlayerMeshEnds(byte[] packet, out PlayerShotOwnerLease lease)')
    Write-MeshSlice $candidateText $candidateSlice $candidateOwnerLease
    Write-MeshSlice $negativeText $negativeSlice $negativeOwnerLease
    if ($candidateOwnerLease -or $negativeOwnerLease) {
        foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) { Add-Type -Path (Join-Path $PSHOME "$name.dll") }
        $result.ownerBoundary = 'Verbatim owner lease admission/current/retirement methods; fixed accepted host slot 0, floor 4, binding 10, session/epoch and integer transport handle. No Hello/envelope/rebind claim; existing mesh cases unchanged.'
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    $common = @('-nologo', '-noconfig', '-langversion:5', '-codepage:65001', '-utf8output', '-target:exe',
        '-main:EtgMultiplayer.PlayerMeshLeaseTests', "-r:$(Join-Path $framework 'System.dll')", "-r:$(Join-Path $framework 'System.Core.dll')")
    foreach ($control in @('candidate', 'negative')) {
        $exe = Join-Path $out "$control.exe"
        $generated.Add($exe)
        $slice = if ($control -eq 'candidate') { $candidateSlice } else { $negativeSlice }
        $ownerLease = if ($control -eq 'candidate') { $candidateOwnerLease } else { $negativeOwnerLease }
        $sources = @($slice, $result.fixture, (Join-Path $PSScriptRoot 'NonBatchMeshTransport.cs'))
        if ($control -eq 'candidate') {
            $sources += @((Join-Path $source 'src/EtgMultiplayerPacketSlice.cs'), (Join-Path $source 'src/EtgMultiplayerCompatBeamRelay.cs'),
                (Join-Path $PSScriptRoot 'MeshStockCatalogBoundary.cs'), (Join-Path $PSScriptRoot 'MeshLeaseCompatBoundary.cs'))
        }
        if ($ownerLease) {
            if ($control -eq 'candidate') { $leaseText = [IO.File]::ReadAllText((Join-Path $source 'src/EtgMultiplayerPlayerShotLease.cs')) }
            else {
                $leaseResult = Invoke-Captured 'negative-owner-source' $git @('-C', $source, 'show', "${NegativeRevision}:src/EtgMultiplayerPlayerShotLease.cs")
                $generated.Add($leaseResult.stdout)
                if ($leaseResult.timedOut -or $leaseResult.exitCode -ne 0) { throw 'NEGATIVE_OWNER_SOURCE_BLOCKED' }
                $leaseText = [IO.File]::ReadAllText($leaseResult.stdout)
            }
            $leaseSlice = Join-Path $out "$control-OwnerLease.cs"
            Write-OwnerSlice $leaseText $leaseSlice
            $sources += @($leaseSlice, (Join-Path $PSScriptRoot 'PlayerMeshLeaseOwnerBoundary.cs'))
        }
        $defines = @(if ($control -eq 'candidate') { '/define:MESH_STOCK_COMPAT' })
        $compile = Invoke-Captured "$control-compile" $compiler ($common + $defines + @("-out:$exe") + $sources)
        if ($compile.timedOut -or $compile.exitCode -ne 0) { throw "$control COMPILE_BLOCKED (not valid negative behavior evidence)" }
        $test = Invoke-Captured "$control-test" $exe @()
        $result[$control] = $test
        if ($test.timedOut) { throw "$control TEST_TIMEOUT" }
        $raw = [IO.File]::ReadAllText($test.stdout)
        if ($control -eq 'candidate') {
            if ($test.exitCode -ne 0 -or $raw -notmatch 'BEAM849 SUMMARY failures=0') { throw 'CANDIDATE_TEST_FAILED' }
        } else {
            $requiredFailures = @(
                'FAIL BEAM987 dirty round-robin covers 25 meshes within 2 ticks',
                'FAIL BEAM987 dirty round-robin covers 49 meshes within 3 ticks',
                'FAIL BEAM987 dirty round-robin covers 128 meshes within 6 ticks',
                'FAIL BEAM987 invalid meshes advance cursor by inspected slots',
                'FAIL BEAM987 byte-budget cursor includes invalid inspected slot',
                'FAIL BEAM987 red change sends before refresh',
                'FAIL BEAM987 green change sends before refresh',
                'FAIL BEAM987 blue change sends before refresh',
                'FAIL BEAM987 alpha change sends before refresh',
                'FAIL BEAM987 vertex-x change sends before refresh',
                'FAIL BEAM987 vertex-y change sends before refresh',
                'FAIL BEAM987 vertex-z change sends before refresh',
                'FAIL BEAM987 negative-vertex-x change sends before refresh',
                'FAIL BEAM987 negative-vertex-y change sends before refresh',
                'FAIL BEAM987 negative-vertex-z change sends before refresh',
                'FAIL BEAM987 uv-x change sends before refresh',
                'FAIL BEAM987 uv-y change sends before refresh',
                'FAIL BEAM987 position-x change sends before refresh',
                'FAIL BEAM987 position-y change sends before refresh',
                'FAIL BEAM987 position-z change sends before refresh',
                'FAIL BEAM987 emission change sends before refresh',
                'FAIL BEAM987 equal wire values stay deduplicated before refresh'
            )
            if ($test.exitCode -eq 0) { throw 'DELIVERY_ORIGINAL_UNEXPECTED_PASS' }
            foreach ($line in $requiredFailures) {
                if (-not $raw.Contains($line)) { throw "DELIVERY_ORIGINAL_REQUIRED_FAILURE_MISSING $line" }
            }
            foreach ($case in @('stable', 'drop', 'wouldblock', 'change-budget', 'round-robin', 'end-ttl')) {
                if (-not $raw.Contains("CASE $case failures=0")) { throw "DELIVERY_ORIGINAL_LEASE_REGRESSION $case" }
            }
            if ($raw -notmatch 'BEAM849 SUMMARY failures=[1-9][0-9]*') { throw 'DELIVERY_ORIGINAL_SUMMARY_MISSING' }
            Write-Result 'BEAM987 original product failed delivery/dirty-payload assertions and retained all BEAM849 cases with the same full fixture.'
        }
    }
    $result.status = 'passed'
    $exit = 0
    Write-Result 'BEAM987 PASS scoped offline candidate + current baseline negative, both retaining BEAM849 cases; no Unity/Steam/native/pixels'
} catch {
    $result.status = if ($null -ne $result.candidate -and $result.candidate.exitCode -ne 0) { 'failed' } else { 'blocked' }
    $result.error = "$_"
    Write-Result "BEAM987 $($result.status): $_"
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
            Write-Result "BEAM987 cleanup removed generated $path"
        }
        # negative-source.stdout.log is the duplicate full original source, not behavior evidence.
        $sourceCopy = Join-Path $out 'negative-source.stdout.log'
        if (Test-Path -LiteralPath $sourceCopy) {
            if ((Get-Item -LiteralPath $sourceCopy).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SOURCE_COPY_REPARSE' }
            if ((Get-Acl -LiteralPath $sourceCopy).Owner -ne $owner) { throw 'SOURCE_COPY_OWNER_MISMATCH' }
            Remove-Item -LiteralPath $sourceCopy -Confirm:$false
        }
        $result.cleanup = 'removed generated slices/exes and duplicate original source; retained result and raw compile/test logs; no local/cache'
        Write-Result "BEAM987 cleanup $($result.cleanup)"
    } catch {
        $exit = 1
        $result.status = 'blocked'
        $result.cleanup = "blocked: $_"
        Write-Result "BEAM987 cleanup BLOCKED: $_"
    }
    [IO.File]::WriteAllText((Join-Path $out 'result.json'), ($result | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
}
exit $exit
