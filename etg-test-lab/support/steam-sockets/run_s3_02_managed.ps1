<#
.SYNOPSIS
    Minimal DTO-level (Adapter mode) suite runner used for the S3-02 managed evidence.

.DESCRIPTION
    The original Steam DTO-level suite refuses to run under PowerShell Core (it throws by design), and this
    session must not fall back to Windows PowerShell 5.1.  This script therefore repeats that script's
    Adapter-mode source set verbatim (cross-checked against the recorded inputs.csv of the run
    build\next-round\steam-sockets-20260928-211958-154-fcea7a1f) and drives the same compiled harness,
    so the S3-02 managed cases can be executed and archived without touching the shared runner.

    -TransportSource swaps exactly one product source file: the working copy of
    src\Networking\EtgMultiplayerSteamSocketsTransport.cs by default, or a frozen pre-fix copy.  Everything else
    still comes from the working tree, so a swap isolates the product change under test.

.PARAMETER OutputDirectory
    Where the evidence goes.  Must be a new child directory of build\next-round.

.EXAMPLE
    pwsh -NoProfile -File etg-test-lab\support\steam-sockets\run_s3_02_managed.ps1 -TransportSource build\...\src\EtgMultiplayerSteamSocketsTransport.cs
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$TransportSource,
    [string]$Case,
    [string]$Define
)

$ErrorActionPreference = 'Stop'

$fixture = $PSScriptRoot   # etg-test-lab/support/steam-sockets
$project = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $fixture))
$bridge  = Join-Path $project 'src/Networking'

if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\s3-02-managed-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
$evidenceRoot = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round'))
if (-not $run.StartsWith($evidenceRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputDirectory must be a child directory under build/next-round.'
}
if (Test-Path -LiteralPath $run) { throw "Existing evidence is preserved: $run" }
if ($Case -and $Case -notmatch '^[FCNA]\d{2}$') { throw 'Case must be F01-style, C01-style, N01-style or A01-style.' }

$transport = Join-Path $bridge 'EtgMultiplayerSteamSocketsTransport.cs'
if ($TransportSource) {
    $resolvedTransport = [IO.Path]::GetFullPath((Join-Path $project $TransportSource))
    if (-not (Test-Path -LiteralPath $resolvedTransport -PathType Leaf)) {
        throw "TransportSource not found: $resolvedTransport"
    }
    $transport = $resolvedTransport
}

$sources = @(
    (Join-Path $fixture 'Contracts.cs'),
    (Join-Path $fixture 'FakeNativeBridge.cs'),
    (Join-Path $fixture 'TestSupport.cs'),
    (Join-Path $fixture 'FixtureTests.cs'),
    (Join-Path $fixture 'CandidateTests.cs'),
    (Join-Path $fixture 'AdapterTests.cs'),
    (Join-Path $fixture 'FakeBridgeExports.cs'),
    (Join-Path $fixture 'ReviewFixTests.cs'),
    (Join-Path $fixture 'ConnectFlowTests.cs'),
    (Join-Path $bridge 'EtgMultiplayerSteamConnectFlow.cs'),
    (Join-Path $bridge 'EtgMultiplayerTransport.cs'),
    (Join-Path $bridge 'EtgMultiplayerProtocol.cs'),
    (Join-Path $bridge 'EtgMultiplayerReliableStream.cs'),
    (Join-Path $bridge 'EtgMultiplayerTransportPolicy.cs'),
    (Join-Path $bridge 'EtgMultiplayerSteamSocketsNative.cs'),
    $transport,
    (Join-Path $project 'src/Runtime/EtgMultiplayerWorkScheduler.cs'),
    (Join-Path $project 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerBaselineTransfer.cs')
)

New-Item -ItemType Directory -Path $run | Out-Null
$snapshotDir = Join-Path $run 'src'
New-Item -ItemType Directory -Path $snapshotDir | Out-Null

$manifest = @()
$compiled = @()
$index = 0
foreach ($original in $sources) {
    if (-not (Test-Path -LiteralPath $original -PathType Leaf)) { throw "Missing source: $original" }
    $leaf = [IO.Path]::GetFileName($original)
    $snapshot = Join-Path $snapshotDir (('{0:D3}-' -f $index) + $leaf)
    Copy-Item -LiteralPath $original -Destination $snapshot -Force
    $fromHash = (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash
    $toHash   = (Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash
    if ($fromHash -ne $toHash) { throw "Source changed while snapshotting: $original" }
    $manifest += [pscustomobject]@{ kind = 'compiled-source'; original = $original; snapshot = $snapshot; sha256 = $toHash }
    $compiled += $snapshot
    $index++
}

$compiler = 'C:\WINDOWS\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "csc.exe not found: $compiler" }
$manifest += [pscustomobject]@{ kind = 'compiler'; original = $compiler; snapshot = ''; sha256 = (Get-FileHash -LiteralPath $compiler -Algorithm SHA256).Hash }
$manifest += [pscustomobject]@{ kind = 'runner'; original = $MyInvocation.MyCommand.Path; snapshot = ''; sha256 = (Get-FileHash -LiteralPath $MyInvocation.MyCommand.Path -Algorithm SHA256).Hash }
$manifest | Export-Csv -LiteralPath (Join-Path $run 'inputs.csv') -NoTypeInformation -Encoding UTF8

$exe = Join-Path $run 'SteamSocketsTests.exe'
$compileArgs = @('-nologo', '-codepage:65001', '-langversion:5', '-platform:x64', '-target:exe',
    '-main:EtgMultiplayer.SteamSocketsTests.HarnessProgram', '-reference:System.Web.Extensions.dll',
    ('-out:' + $exe))
if ($Define) { $compileArgs += ('-define:' + $Define) }
$compileArgs += $compiled

Write-Host '== Compiling (Adapter mode source set)'
$compileText = & $compiler @compileArgs 2>&1 | Out-String
$compileText | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding UTF8
$compileExit = $LASTEXITCODE
$compileText.Trim() | Write-Host
if ($compileExit -ne 0) {
    "S3-02 managed compile FAILED exit=$compileExit" | Set-Content -LiteralPath (Join-Path $run 'conclusion.txt') -Encoding UTF8
    throw "C# compilation failed (exit $compileExit). See compile.log."
}

Write-Host '== Running harness (Adapter mode)'
$runArgs = @('Adapter', $run, '', '')
if ($Case) { $runArgs[3] = $Case }
$runText = & $exe @runArgs 2>&1 | Out-String
$runText | Set-Content -LiteralPath (Join-Path $run 'run.log') -Encoding UTF8
$runExit = $LASTEXITCODE
$runText.Trim() | Write-Host

"adapter-exit=$runExit" | Set-Content -LiteralPath (Join-Path $run 'conclusion.txt') -Encoding UTF8
Write-Host "== Done exit=$runExit"
Write-Host "   $run"
exit $runExit
