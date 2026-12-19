param()

$ErrorActionPreference = 'Stop'

function Assert-PlainScratch([string]$path) {
    for ($a=$path; $a; $a=Split-Path -Parent $a) {
        if ((Test-Path -LiteralPath $a) -and ((Get-Item -LiteralPath $a -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Linked scratch path: $a"
        }
    }
}

function Remove-OwnedScratch([string]$path,[string]$owner,[string[]]$names) {
    Assert-PlainScratch $path
    if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner changed.' }
    $files=@(Get-ChildItem -LiteralPath $path -Force)
    foreach ($f in $files) {
        if ($f.PSIsContainer -or ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $f.Name -notin $names -or (Get-Acl -LiteralPath $f.FullName).Owner -ne $owner) {
            throw "Unexpected scratch entry: $($f.FullName)"
        }
    }
    foreach ($f in $files) { [IO.File]::Delete($f.FullName) }
    [IO.Directory]::Delete($path,$false)
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$parent = Join-Path ([IO.Path]::GetTempPath()) 'next-round'
Assert-PlainScratch $parent
$parentCreated = -not (Test-Path -LiteralPath $parent)
if ($parentCreated) { $null = New-Item -ItemType Directory -Path $parent }
$parentOwner = (Get-Acl -LiteralPath $parent).Owner
$run = Join-Path $parent ('steam-sockets-runner-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$script = Join-Path $PSScriptRoot '../../offline/Networking/contracts/test_steam_sockets.ps1'
$controls = Join-Path $project 'etg-test-lab/support/steam-sockets/controls/RunnerControlCandidates.cs'
$checks = @(
    @{ name = 'fixture'; mode = 'Fixture'; factory = ''; expected = 0; status = 'PASS'; passed = 14; blocked = 0; failed = 0 },
    @{ name = 'missing-product'; mode = 'Candidate'; factory = ''; expected = 2; status = 'BLOCKED'; passed = 0; blocked = 16; failed = 0 },
    @{ name = 'assertion-failure'; mode = 'Candidate'; factory = 'FailingCandidate'; expected = 1; status = 'FAIL'; passed = 0; blocked = 0; failed = 1 },
    @{ name = 'unsupported-driver'; mode = 'Candidate'; factory = 'BlockedCandidate'; expected = 2; status = 'BLOCKED'; passed = 0; blocked = 1; failed = 0 },
    @{ name = 'timeout'; mode = 'Candidate'; factory = 'HangingCandidate'; expected = 3; status = 'ERROR'; passed = 0; blocked = 0; failed = 0 }
)
$rows = @()
try {
foreach ($check in $checks) {
    $child = Join-Path $run $check.name
    $arguments = @('-NoProfile', '-NonInteractive', '-File', $script,
        '-Mode', $check.mode, '-OutputDirectory', $child)
    if ($check.mode -eq 'Candidate') { $arguments += @('-CandidateSources', $controls) }
    if ($check.factory) {
        $arguments += @('-CandidateFactory',
            ('EtgMultiplayer.SteamSocketsTests.Controls.' + $check.factory), '-Case', 'C01')
    }
    if ($check.name -eq 'timeout') { $arguments += @('-TimeoutSeconds', '1') }
    $log = @(& pwsh @arguments 2>&1)
    $actual = $LASTEXITCODE
    $log | Out-File -LiteralPath (Join-Path $run ($check.name + '.log')) -Encoding UTF8
    $report = Get-Content -LiteralPath (Join-Path $child 'runner.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $ok = $actual -eq $check.expected -and $report.exitCode -eq $actual -and $report.status -eq $check.status -and -not $report.productVerified
    if ($check.name -eq 'timeout') { $ok = $ok -and $report.timedOut }
    else {
        $result = Get-Content -LiteralPath (Join-Path $child 'results.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        $ok = $ok -and $result.passed -eq $check.passed -and $result.blocked -eq $check.blocked -and $result.failed -eq $check.failed -and -not $result.productVerified
    }
    $rows += [pscustomobject]@{ name = $check.name; passed = [bool]$ok; expectedExit = $check.expected; actualExit = $actual; evidence = $child }
    Write-Output ("{0} runner-control {1} expected={2} actual={3}" -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $check.name, $check.expected, $actual)
}
$rows | ConvertTo-Json -Depth 5 | Out-File -LiteralPath (Join-Path $run 'runner-checks.json') -Encoding UTF8
Write-Output "STEAM_SOCKETS_RUNNER_EVIDENCE $run"
if (@($rows | Where-Object { -not $_.passed }).Count -gt 0) { exit 1 }
exit 0
} finally {
    foreach ($check in $checks) {
        $child = Join-Path $run $check.name
        if (Test-Path -LiteralPath $child) {
            Remove-OwnedScratch $child $owner @('SteamSocketsTests.exe','compile.log','run.log','stderr.log','runner.json','results.json','cases.csv')
        }
    }
    $logs = @($checks | ForEach-Object { $_.name + '.log' })
    Remove-OwnedScratch $run $owner ($logs + 'runner-checks.json')
    if ($parentCreated) { Remove-OwnedScratch $parent $parentOwner @() }
}
