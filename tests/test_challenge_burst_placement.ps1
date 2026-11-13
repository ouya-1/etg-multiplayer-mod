#requires -Version 7.0
param(
    [string]$OutputDirectory,
    [string]$SourceRevision
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm488-' + [Guid]::NewGuid().ToString('N'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
if (-not $tempRoot.EndsWith([string][IO.Path]::DirectorySeparatorChar)) {
    $tempRoot += [string][IO.Path]::DirectorySeparatorChar
}
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output directory must be below the system TEMP root'
}
if ((Split-Path -Leaf $run) -notmatch '^etgm488-[0-9a-fA-F-]{32,36}$') {
    throw 'Output directory must be a fresh etgm488-<GUID> directory'
}
if (Test-Path -LiteralPath $run) { throw 'Output directory must be fresh' }
function Assert-NoReparseChain([string]$path) {
    $current = [IO.Path]::GetFullPath($path)
    while ($current) {
        $item = Get-Item -LiteralPath $current -Force
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse point in output path chain: $current"
        }
        $parent = [IO.Path]::GetDirectoryName($current)
        if (-not $parent -or $parent -eq $current) { break }
        $current = $parent
    }
}
$null = New-Item -ItemType Directory -Path $run
Assert-NoReparseChain $run
Write-Output "CHALLENGE_BURST_PLACEMENT_OUTPUT $run"

$sourcePath = 'src/EtgMultiplayerChallengeRooms.cs'
$methodMarker = '        public static bool RoomChallengeBurstPointPrefix('
if ($SourceRevision) {
    $source = (& git -C $project show ("${SourceRevision}:${sourcePath}")) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "git show failed for $SourceRevision`:$sourcePath" }
    $sourceMode = 'git-show'
} else {
    $source = [IO.File]::ReadAllText((Join-Path $project $sourcePath))
    $sourceMode = 'worktree'
}

$first = $source.IndexOf($methodMarker, [StringComparison]::Ordinal)
$second = if ($first -ge 0) {
    $source.IndexOf($methodMarker, $first + $methodMarker.Length, [StringComparison]::Ordinal)
} else {
    -1
}
if ($first -lt 0 -or $second -ge 0) {
    throw 'Expected exactly one RoomChallengeBurstPointPrefix method'
}
$brace = $source.IndexOf('{', $first)
if ($brace -lt 0) { throw 'RoomChallengeBurstPointPrefix has no body' }
$depth = 0
$end = -1
for ($index = $brace; $index -lt $source.Length; $index++) {
    if ($source[$index] -eq '{') {
        $depth++
    } elseif ($source[$index] -eq '}') {
        $depth--
        if ($depth -eq 0) {
            $end = $index
            break
        }
    }
}
if ($end -lt $brace) { throw 'RoomChallengeBurstPointPrefix body is not balanced' }
$method = $source.Substring($first, $end - $first + 1)

$generated = Join-Path $run 'ExtractedBurstPoint.cs'
$generatedText = @"
using System;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
$method
    }
}
"@
[IO.File]::WriteAllText($generated, $generatedText, (New-Object System.Text.UTF8Encoding($false)))

$fixture = Join-Path $PSScriptRoot 'ChallengeBurstPlacementTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$executable = Join-Path $run 'ChallengeBurstPlacementTests.exe'
$compileLog = Join-Path $run 'compile.log'
$testLog = Join-Path $run 'test.log'
& $compiler -nologo -codepage:65001 -utf8output -langversion:5 "-out:$executable" $generated $fixture *> $compileLog
$compileExit = $LASTEXITCODE
$runExit = $null
$summary = $null
if ($compileExit -eq 0) {
    $testOutput = @(& $executable 2>&1 | Tee-Object -FilePath $testLog)
    $runExit = $LASTEXITCODE
    $summary = @($testOutput | Where-Object {
        $_ -match '^CHALLENGE_BURST_PLACEMENT scenarios=\d+ checks=\d+ failures=\d+ status=(PASS|FAIL) nativeUniformity=unmeasured$'
    }) | Select-Object -Last 1
}

$currentOwner = [Security.Principal.WindowsIdentity]::GetCurrent().Name
function Clear-OwnedArtifact([string]$name) {
    $path = [IO.Path]::GetFullPath((Join-Path $run $name))
    $prefix = $run + [string][IO.Path]::DirectorySeparatorChar
    try {
        if (-not $path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            return [ordered]@{ name = $name; path = $path; status = 'SKIPPED_OUTSIDE_RUN' }
        }
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            return [ordered]@{ name = $name; path = $path; status = 'ABSENT' }
        }
        $file = Get-Item -LiteralPath $path -Force
        if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            return [ordered]@{ name = $name; path = $path; status = 'SKIPPED_REPARSE' }
        }
        $owner = (Get-Acl -LiteralPath $path).Owner
        if (-not [string]::Equals($owner, $currentOwner, [StringComparison]::OrdinalIgnoreCase)) {
            return [ordered]@{ name = $name; path = $path; status = 'SKIPPED_OWNER'; owner = $owner }
        }
        try {
            $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
            $stream.Dispose()
        } catch {
            return [ordered]@{ name = $name; path = $path; status = 'SKIPPED_CONSUMER' }
        }
        Remove-Item -LiteralPath $path -Force
        return [ordered]@{ name = $name; path = $path; status = 'REMOVED' }
    } catch {
        return [ordered]@{
            name = $name
            path = $path
            status = 'SKIPPED_CLEANUP_ERROR'
            error = $_.Exception.Message
        }
    }
}

$cleanup = @(
    Clear-OwnedArtifact 'ExtractedBurstPoint.cs'
    Clear-OwnedArtifact 'ChallengeBurstPlacementTests.exe'
)

$resultPath = Join-Path $run 'result.json'
$retained = @('result.json')
if (Test-Path -LiteralPath $compileLog -PathType Leaf) { $retained += 'compile.log' }
if (Test-Path -LiteralPath $testLog -PathType Leaf) { $retained += 'test.log' }
$result = [ordered]@{
    test = 'challenge-burst-placement'
    outputDirectory = $run
    compileSource = [ordered]@{
        mode = $sourceMode
        revision = if ($SourceRevision) { $SourceRevision } else { $null }
        path = $sourcePath
        method = 'RoomChallengeBurstPointPrefix'
        methodCharacters = $method.Length
    }
    compileExit = $compileExit
    runExit = $runExit
    summary = $summary
    cleanup = $cleanup
    pathChecks = [ordered]@{
        entry = 'output directory and every ancestor to the filesystem root had no reparse point'
        artifactLeaf = 'each cleanup artifact is checked for a leaf reparse point'
    }
    cleanupPolicy = [ordered]@{
        owner = $currentOwner
        consumer = 'exclusive FileShare.None open before removal'
        remove = 'Remove-Item -LiteralPath <absolute artifact path> -Force'
    }
    retained = $retained
    fakeBoundaries = @(
        'RoomHandler.GetRandomAvailableCell evaluates the complete supplied cell set, records validator-approved AcceptedCells, then returns the first recorded cell as an explicit fake choice.'
        'Room identity, Unity Vector2 distance, floating point arithmetic and nullable cell results are offline fakes.'
        'The fixture records one delegated call per invocation and does not measure the native random distribution.'
    )
    limitations = @(
        'The actual RoomChallengeBurstPointPrefix method is extracted from the selected revision and compiled against fakes.'
        'No Unity, Assembly-CSharp, RoomHandler native random body, game process or native cell eligibility is executed.'
        'PASS or FAIL only establishes the validator decision for the supplied candidate sets, not native uniform sampling.'
    )
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $resultPath -Encoding utf8
Write-Output "CHALLENGE_BURST_PLACEMENT_RESULT $resultPath"

if ($compileExit -ne 0 -or $runExit -ne 0 -or -not $summary) { exit 1 }
exit 0
