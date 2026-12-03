[CmdletBinding()]
param(
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = '',
    [string]$BaselineRef = ''
)

$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$fixture = Join-Path $PSScriptRoot 'SteamRosterUnicodeTests.cs'
$caseNames = @('sanitizer-32', 'storage-24', 'display-width', 'roster-composition')
$requiredFailures = @(
    'sanitizer excludes crossing pair variant=0',
    'trimmed sanitizer boundary uses the empty-name placeholder',
    'storage boundary excludes the whole crossing emoji',
    'width boundary retains the complete emoji that fits',
    'wide first character leaves room for ellipsis'
)
$run = New-OfflineFixture $OutputDirectory 'etgm-steam-roster-unicode-'
$result = [ordered]@{
    issue = 1603; status = 'blocked'; cleanup = 'pending'; runs = $run.Runs
    sourceDirectory = $sourceRoot; fixture = $fixture; baselineRef = $BaselineRef
    boundary = 'Complete Transport.cs and SteamLobby.cs with the same CLR fixture. No Steam runtime, Unity UI or font rendering.'
}
$failure = $null
try {
    $labels = if ($BaselineRef) { @('candidate', 'baseline') } else { @('candidate') }
    foreach ($label in $labels) {
        $record = [ordered]@{
            status = 'blocked'; compileExit = $null; testExit = $null
            checks = $null; failures = $null; cases = @(); namedFailures = @()
        }
        $result[$label] = $record
        $sources = @()
        foreach ($name in @('EtgMultiplayerTransport.cs', 'EtgMultiplayerSteamLobby.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')) {
            if ($label -eq 'baseline') {
                $text = @(& git -C $project show ($BaselineRef + ':src/' + $name) 2>&1)
                if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline file: $name" }
                $path = Join-Path $run.Scratch $name
                [IO.File]::WriteAllText($path, ($text -join "`n"))
                $sources += $path
            } else {
                $sources += Join-Path $sourceRoot $name
            }
        }
        $exe = Join-Path $run.Scratch ($label + '.exe')
        $arguments = @('-nologo', '-noconfig', '-codepage:65001', '-utf8output', '-langversion:5', '-target:exe',
            ('-reference:' + (Join-Path (Split-Path -Parent $compiler) 'System.dll')),
            ('-reference:' + (Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')),
            ('-out:' + $exe)) + $sources + @($fixture)
        $compile = Invoke-OfflineFixtureProcess $run $compiler $arguments ($label + '-compile')
        $record.compileExit = $compile.ExitCode
        if ($compile.ExitCode -ne 0) { throw "$label compilation failed; see $label-compile.log." }
        $record.status = 'failed'
        $test = Invoke-OfflineFixtureProcess $run $exe @() $label
        $record.testExit = $test.ExitCode
        $summary = [regex]::Match($test.Text, '(?m)^STEAM_ROSTER_UNICODE_RESULT checks=(?<checks>\d+) fail=(?<failures>\d+)\r?$')
        if (-not $summary.Success -or [int]$summary.Groups['checks'].Value -le 0) {
            throw "$label fixture summary missing or empty."
        }
        $record.checks = [int]$summary.Groups['checks'].Value
        $record.failures = [int]$summary.Groups['failures'].Value
        $lines = @($test.Text -split '\r?\n')
        $record.cases = @($lines | Where-Object { $_ -match '^CASE ' })
        $record.cases | Write-Output
        Write-Output $summary.Value
        foreach ($caseName in $caseNames) {
            $expected = if ($label -eq 'candidate') { 'PASS' } else { 'FAIL' }
            if ($record.cases -notcontains "CASE $caseName $expected") {
                throw "$label is missing named case: $caseName $expected."
            }
        }
        if ($label -eq 'baseline') {
            $failedLines = @($lines | Where-Object { $_ -match '^FAIL ' })
            if ($test.ExitCode -ne 1 -or $record.failures -le 0) { throw 'Baseline did not fail its behavior checks.' }
            foreach ($required in $requiredFailures) {
                if ($failedLines -notcontains ('FAIL ' + $required)) {
                    throw "Baseline is missing named counterexample: $required"
                }
                $record.namedFailures += 'FAIL ' + $required
                Write-Output ('FAIL ' + $required)
            }
            $record.status = 'expected-failure-confirmed'
        } else {
            if ($test.ExitCode -ne 0 -or $record.failures -ne 0) { throw 'Candidate Unicode behavior checks failed.' }
            $record.status = 'passed'
        }
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.status = 'failed'
    $result.error = $_.Exception.Message
} finally {
    try {
        Remove-OfflineFixtureScratch $run
        $result.cleanup = 'passed'
    } catch {
        $result.cleanup = 'blocked'
        $result.cleanupError = $_.Exception.Message
        $result.status = 'blocked'
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { throw $failure }
Write-Output 'STEAM_ROSTER_UNICODE_FIXTURE passed'
