#requires -Version 7.0
param(
    [string]$OutputDirectory,
    [string]$SourceDirectory,
    [string]$SourceRevision
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = $project }
$sourceRoot = [IO.Path]::GetFullPath($SourceDirectory)
if (-not (Test-Path -LiteralPath $sourceRoot -PathType Container)) {
    throw "Source directory not found: $sourceRoot"
}
$relativeRooms = 'src/EtgMultiplayerRooms.cs'
$relativeAdmission = 'src/EtgMultiplayerRoomAdmission.cs'
if (-not $SourceRevision) {
    foreach ($relative in @($relativeRooms, $relativeAdmission)) {
        if (-not (Test-Path -LiteralPath (Join-Path $sourceRoot $relative) -PathType Leaf)) {
            throw "Source file not found: $relative"
        }
    }
}
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm500-' + [guid]::NewGuid().ToString('N'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
if (-not $tempRoot.EndsWith([string][IO.Path]::DirectorySeparatorChar)) {
    $tempRoot += [string][IO.Path]::DirectorySeparatorChar
}
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output directory must be below the system TEMP root'
}
if ((Split-Path -Leaf $run) -notmatch '^etgm500-[0-9a-fA-F-]{32,36}$') {
    throw 'Output directory must be a fresh etgm500-<GUID> directory'
}
if (Test-Path -LiteralPath $run) { throw 'Output directory must be fresh' }
$ancestor = [IO.Path]::GetDirectoryName($run)
while ($ancestor) {
    $directory = Get-Item -LiteralPath $ancestor -Force
    if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Reparse point in output ancestor: $ancestor"
    }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}

function Read-Source([string]$relative) {
    if ($SourceRevision) {
        $text = (& git -C $sourceRoot show ("${SourceRevision}:${relative}")) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw "git show failed for $SourceRevision`:$relative" }
        return $text
    }
    return [IO.File]::ReadAllText((Join-Path $sourceRoot $relative))
}

function Extract-Method([string]$text, [string]$signature) {
    $first = $text.IndexOf($signature, [StringComparison]::Ordinal)
    $second = if ($first -ge 0) {
        $text.IndexOf($signature, $first + $signature.Length, [StringComparison]::Ordinal)
    } else {
        -1
    }
    if ($first -lt 0 -or $second -ge 0) { throw "Expected exactly one method: $signature" }
    $brace = $text.IndexOf('{', $first)
    if ($brace -lt 0) { throw "Method has no body: $signature" }
    $depth = 0
    $end = -1
    for ($index = $brace; $index -lt $text.Length; $index++) {
        if ($text[$index] -eq '{') {
            $depth++
        } elseif ($text[$index] -eq '}') {
            $depth--
            if ($depth -eq 0) {
                $end = $index
                break
            }
        }
    }
    if ($end -lt $brace) { throw "Method body is not balanced: $signature" }
    return $text.Substring($first, $end - $first + 1)
}

$rooms = Read-Source $relativeRooms
$admission = Read-Source $relativeAdmission
$tick = Extract-Method $rooms '        private void TickRemoteRoomEvents(int slot, RoomHandler room)'
$occupant = Extract-Method $admission '        private bool IsLivingLocalRoomOccupant(PlayerController player)'
$fixture = Join-Path $PSScriptRoot 'ArtfulDodgerRoomEventsTests.cs'
$fixtureText = [IO.File]::ReadAllText($fixture)
$anchor = '        internal static int RunRoomEventSuite()'
$anchorIndex = $fixtureText.IndexOf($anchor, [StringComparison]::Ordinal)
if ($anchorIndex -lt 0) { throw 'Room event fixture anchor not found' }

$null = New-Item -ItemType Directory -Path $run
$generated = Join-Path $run 'ExtractedRoomEvents.cs'
$combined = $fixtureText.Substring(0, $anchorIndex) + $tick + "`r`n`r`n" + $occupant + "`r`n`r`n" + $fixtureText.Substring($anchorIndex)

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'ArtfulDodgerRoomEventsTests.exe'
$compileLog = Join-Path $run 'compile.log'
$testLog = Join-Path $run 'test.log'
$compileExit = $null
$testExit = $null
$checks = $null
$failed = $null
$summary = $null
$executionError = $null
$currentOwner = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$outPrefix = $run + [string][IO.Path]::DirectorySeparatorChar
$consumerCount = $null
$cleanup = @()
$cleanupError = $null
try {
    [IO.File]::WriteAllText($generated, $combined, (New-Object Text.UTF8Encoding($false)))
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $generated *> $compileLog
    $compileExit = $LASTEXITCODE
    if ($compileExit -eq 0) {
        $testLines = @(& $exe 2>&1 | Tee-Object -FilePath $testLog)
        $testExit = $LASTEXITCODE
        $summaries = @($testLines | Select-String '^ARTFUL-DODGER-ROOM-EVENTS checks=(\d+) failures=(\d+) syntheticFakes=true nativeUnityExecution=false$')
        if ($summaries.Count -ne 1) { throw 'Expected one complete test summary' }
        $summary = $summaries[0]
        $checks = [int]$summary.Matches[0].Groups[1].Value
        $failed = [int]$summary.Matches[0].Groups[2].Value
        $failureLines = @($testLines | Where-Object { ([string]$_).StartsWith('FAIL ') })
        if ($checks -le 0 -or $failed -ne $failureLines.Count) {
            throw 'Test summary does not match executed checks/failure lines'
        }
    }
} catch {
    $executionError = $_.Exception.Message
} finally {
    try {
        $consumerCount = @((Get-CimInstance Win32_Process) | Where-Object {
            $_.ExecutablePath -eq $exe -or ($_.Name -eq 'csc.exe' -and $_.CommandLine -and
                $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0)
        }).Count
        if ($consumerCount -ne 0) { throw 'Owned compiler or test is still active' }
        foreach ($path in @($generated, $exe)) {
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
                $cleanup += [ordered]@{ name = [IO.Path]::GetFileName($path); status = 'ABSENT' }
                continue
            }
            $absolute = [IO.Path]::GetFullPath($path)
            if (-not $absolute.StartsWith($outPrefix, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Cleanup target escaped output: $absolute"
            }
            $item = Get-Item -LiteralPath $absolute -Force
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                -not [string]::Equals((Get-Acl -LiteralPath $absolute).Owner, $currentOwner, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Cleanup target has unexpected ownership or reparse point: $absolute"
            }
            $stream = [IO.File]::Open($absolute, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
            $stream.Dispose()
            Remove-Item -LiteralPath $absolute -Force
            $cleanup += [ordered]@{ name = $item.Name; status = 'REMOVED' }
        }
    } catch {
        $cleanupError = $_.Exception.Message
    }
}

$resultPath = Join-Path $run 'result.json'
$testStatus = if ($null -ne $compileExit -and $compileExit -eq 0 -and $null -ne $testExit -and $testExit -eq 0 -and
    $null -ne $failed -and $failed -eq 0 -and -not $executionError) { 'PASS' } else { 'FAIL' }
$result = [ordered]@{
    test = 'artful-dodger-room-events'
    status = if ($cleanupError) { 'BLOCKED_CLEANUP' } else { $testStatus }
    testStatus = $testStatus
    outputDirectory = $run
    sourceDirectory = $sourceRoot
    sourceRevision = if ($SourceRevision) { $SourceRevision } else { $null }
    syntheticFakes = $true
    nativeUnityExecution = $false
    compileExit = $compileExit
    testExit = $testExit
    synchronousChildrenCompleted = ($null -ne $compileExit -and ($compileExit -ne 0 -or $null -ne $testExit))
    checks = $checks
    failures = $failed
    summary = if ($summary) { $summary.ToString() } else { $null }
    cleanup = $cleanup
    cleanupConsumers = $consumerCount
    cleanupError = $cleanupError
    executionError = $executionError
    retained = @('result.json', 'compile.log') + $(if (Test-Path -LiteralPath $testLog) { @('test.log') } else { @() })
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $resultPath -Encoding utf8
Write-Output "ARTFUL-DODGER-ROOM-EVENTS-RESULT $resultPath"
if ($result.status -ne 'PASS') { exit 1 }
exit 0
