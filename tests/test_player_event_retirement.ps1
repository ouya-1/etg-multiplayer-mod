#requires -Version 7.0
param(
    [string]$CandidateRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$BaselineRef = 'b36e61bd',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
$CandidateRoot = (Resolve-Path -LiteralPath $CandidateRoot).Path
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $CandidateRoot ('build/player-event-retirement-' + [Guid]::NewGuid().ToString('N'))
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Output directory must be new' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
Write-Output "OUTPUT=$OutputDirectory"

function Read-Product([string]$Name, [string]$Revision) {
    if (-not $Revision) { return [IO.File]::ReadAllText((Join-Path $CandidateRoot "src/$Name")) }
    $sourceLines = @(& git -C $CandidateRoot show "${Revision}:src/$Name")
    if ($LASTEXITCODE -ne 0) { throw "Cannot read $Revision / $Name" }
    return $sourceLines -join "`n"
}

function Get-Method([string]$Source, [string]$Signature) {
    $start = $Source.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing source method: $Signature" }
    $opening = $Source.IndexOf('{', $start)
    $depth = 0
    for ($position = $opening; $position -lt $Source.Length; $position++) {
        if ($Source[$position] -eq '{') { $depth++ }
        elseif ($Source[$position] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Source.Substring($start, $position - $start + 1) }
        }
    }
    throw "Unclosed source method: $Signature"
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$results = [Collections.Generic.List[object]]::new()
foreach ($label in @('current', 'baseline')) {
    $revision = if ($label -eq 'baseline') { $BaselineRef } else { '' }
    $runDirectory = Join-Path $OutputDirectory $label
    $null = New-Item -ItemType Directory -Path $runDirectory
    $sourcePaths = [Collections.Generic.List[string]]::new()
    foreach ($name in @('EtgMultiplayerPlayerItemPoof.cs', 'EtgMultiplayerPlayerItemPoofWire.cs',
        'EtgMultiplayerKickableKickAudio.cs', 'EtgMultiplayerKickableKickAudioWire.cs')) {
        $path = Join-Path $runDirectory $name
        [IO.File]::WriteAllText($path, (Read-Product $name $revision))
        $sourcePaths.Add($path)
    }
    $session = Read-Product 'EtgMultiplayerSession.cs' $revision
    $mod = Read-Product 'EtgMultiplayerMod.cs' $revision
    $protocol = Read-Product 'EtgMultiplayerProtocol.cs' $revision
    $members = @(
        (Get-Method $session 'private void RemoveRemotePlayer('),
        (Get-Method $session 'private void ClearPeerState('),
        (Get-Method $session 'private void DropConnection('),
        (Get-Method $session 'private void ResetRemotePoseState('),
        (Get-Method $mod 'private void ClearGhosts(')
    )
    if ($session.Contains('private void ClearRemotePlayers(')) {
        $members += Get-Method $session 'private void ClearRemotePlayers('
    }
    $constants = foreach ($name in @('Magic', 'Revision', 'EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload')) {
        $match = [regex]::Match($protocol, 'public const (?:uint|byte|int) ' + $name + '\s*=[^;]+;')
        if (-not $match.Success) { throw "Missing protocol constant $name" }
        $match.Value
    }
    $generated = 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer {' +
        'public static class WireProtocol {' + ($constants -join "`n") +
        'public static Guid OriginKey(uint binding) { return Guid.Empty; }}' +
        'public partial class EtgMultiplayerPlugin { private const byte ProtocolRevision = WireProtocol.Revision;' +
        ($members -join "`n") + '}}'
    $generatedPath = Join-Path $runDirectory 'SessionProduct.cs'
    [IO.File]::WriteAllText($generatedPath, $generated)
    $sourcePaths.Add($generatedPath)
    $sourcePaths.Add((Join-Path $PSScriptRoot 'PlayerEventRetirementTests.cs'))
    foreach ($suffix in 'CompatCatalogHello','CompatWireMap','CompatPickups') { $sourcePaths.Add((Join-Path $CandidateRoot "src/EtgMultiplayer$suffix.cs")) }
    $sourcePaths.Add((Join-Path $PSScriptRoot 'StockPickupWireMapStub.cs'))
    $types = Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'
    if (Test-Path -LiteralPath $types) { $sourcePaths.Add($types) }
    $executable = Join-Path $runDirectory 'PlayerEventRetirementTests.exe'
    $compilerArguments = @('/nologo', '/noconfig', '/langversion:5', '/utf8output', '/codepage:65001', '/define:INSTALLED_PICKUP_FIXTURE',
        '/reference:System.dll', '/reference:System.Core.dll', "/out:$executable") + $sourcePaths.ToArray()
    $compileOutput = @(& $compiler @compilerArguments 2>&1 | ForEach-Object { "$_" })
    $compileExit = $LASTEXITCODE
    $compileOutput | Set-Content -LiteralPath (Join-Path $runDirectory 'compile.log') -Encoding utf8
    $runOutput = @()
    $runExit = $null
    if ($compileExit -eq 0) {
        $runOutput = @(& $executable 2>&1 | ForEach-Object { "$_" })
        $runExit = $LASTEXITCODE
        $runOutput | Set-Content -LiteralPath (Join-Path $runDirectory 'run.log') -Encoding utf8
    }
    $failures = @($runOutput | Where-Object { $_.StartsWith('FAIL ') })
    $expected = @(
        'slot retirement accepts new low poof sequence once',
        'host retirement accepts new low kick sequence once',
        'clear accepts low poof sequence once',
        'disconnect accepts low kick sequence once',
        'epoch accepts low poof sequence once',
        'wire retirement discards old poof scope',
        'binding retirement discards old poof scope',
        'all-clear discards old pending kick'
    )
    $missing = @($expected | Where-Object { $failures -notcontains ('FAIL ' + $_) })
    $passed = $compileExit -eq 0 -and $(if ($label -eq 'current') {
        $runExit -eq 0 -and $failures.Count -eq 0
    } else { $runExit -eq 1 -and $missing.Count -eq 0 })
    $results.Add([pscustomobject]@{
        variant = $label; revision = $revision; passed = $passed
        compileCommand = @($compiler) + $compilerArguments
        compileExit = $compileExit; runExit = $runExit; failures = $failures
        missingExpectedBaselineFailures = $(if ($label -eq 'baseline') { $missing } else { @() })
        output = $runOutput
    })
    Write-Output "VARIANT=$label compile=$compileExit run=$runExit"
    if ($compileExit -ne 0) { $compileOutput | Write-Output }
    $runOutput | Write-Output
}
$passed = @($results | Where-Object { -not $_.passed }).Count -eq 0
[ordered]@{
    passed = $passed
    candidateRoot = $CandidateRoot
    baselineRef = $BaselineRef
    variants = $results.ToArray()
    nativeExecution = $false
    scope = 'complete poof/kick capture, wire, replay and send code; extracted session retirement and ClearGhosts; Unity/Wwise/transport and unrelated session actions are stubs'
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8
if (-not $passed) { throw 'Player event retirement source-bound controls failed' }
Write-Output 'PLAYER-EVENT-RETIREMENT RED/GREEN PASS'
