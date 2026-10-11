param([switch]$Mutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/datagram-faults-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$sources = @('tests/R1EventJournal.cs', 'tests/R1FaultEngine.cs', 'tests/R1FixtureContractTests.cs',
    'tests/R1InputContractTests.cs', 'tests/TestDungeonSchema.cs', 'tests/TestCaseCatalog.cs',
    'tests/TestCaseActions.cs', 'tools/R1UdpFaultProxy.cs', 'tools/R1FaultController.cs',
    'tools/R1InputValidation.cs', 'tests/DatagramFaultTests.cs')
$inputs = @($sources) + @('tests/test_datagram_faults.ps1')
$manifest = foreach ($input in $inputs) {
    $source = Join-Path $project $input
    $snapshot = Join-Path $out (Split-Path -Leaf $input)
    Copy-Item -LiteralPath $source -Destination $snapshot
    [ordered]@{ source=$source; frozen=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
$assets = Join-Path $out 'assets'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'assets/test-dungeon') -Destination $assets -Recurse
$manifest += @(Get-ChildItem -LiteralPath $assets -File -Recurse | ForEach-Object {
    [ordered]@{ frozen=$_.FullName; sha256=(Get-FileHash -LiteralPath $_.FullName).Hash }
})
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8NoBOM
$engine = [IO.File]::ReadAllText((Join-Path $out 'R1FaultEngine.cs'))
$cases = @(
    @('Baseline', '', '', ''),
    @('Admission', 'datagram || (facts.parsed && facts.gameplay)', '(facts.parsed && facts.gameplay)', 'all datagrams delayed'),
    @('Protocol', 'datagram ? protocol != 0', 'datagram ? false', 'raw protocol must be zero'),
    @('Rules', 'rules.Length != 0 || ', '', 'raw directed rules rejected'),
    @('Control', ' || !includeControlInOutage', '', 'raw control exemption rejected'),
    @('Decode', 'new R1PacketFacts { protocol = 0, error = "not-decoded/datagram-scope" }', 'R1PacketFacts.Parse(packet)', 'raw metadata makes no decode claim'),
    @('Latency', 'gameplay ? plan.latencyMs', 'false ? plan.latencyMs', 'all datagrams delayed'),
    @('Loss', 'draw % 100', '100', 'all datagrams dropped'),
    @('Duplicate', 'gameplay && (int)((draw >> 16) % 100)', 'gameplay && 100', 'all duplicates delayed two ms'),
    @('Clone', '(byte[])packet.Clone()', 'packet', 'queued payload owned'),
    @('Cap', 'PendingCount >= 8192', 'PendingCount > 8192', 'raw queue bounded')
)
$results = foreach ($case in $cases) {
    if ($case[0] -ne 'Baseline' -and -not $Mutations) { continue }
    $dir = Join-Path $out $case[0]
    $null = New-Item -ItemType Directory -Path $dir
    $body = $engine
    if ($case[1]) {
        if (-not $body.Contains($case[1])) { throw "Missing mutation anchor: $($case[0])" }
        $body = $body.Replace($case[1], $case[2])
    }
    $generated = Join-Path $dir 'R1FaultEngine.cs'
    [IO.File]::WriteAllText($generated, $body, [Text.UTF8Encoding]::new($false))
    $frozenSources = @($sources | Where-Object { $_ -ne 'tests/R1FaultEngine.cs' } |
        ForEach-Object { Join-Path $out (Split-Path -Leaf $_) }) + @($generated)
    $exe = Join-Path $dir 'tests.exe'
    & (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe') /nologo /utf8output /langversion:5 `
        "/out:$exe" /r:System.Web.Extensions.dll @frozenSources 2>&1 |
        Set-Content -LiteralPath (Join-Path $dir 'compile.log')
    if ($LASTEXITCODE -ne 0) { throw "Fault test compilation failed: $dir" }
    $arguments = if ($case[0] -eq 'Baseline') { @($dir, $assets) } else { @() }
    $output = @(& $exe @arguments 2>&1)
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $dir 'result.log')
    $passed = if ($case[0] -eq 'Baseline') { $exit -eq 0 } else {
        $exit -ne 0 -and ($output -join "`n").Contains('FAIL: ' + $case[3])
    }
    if (-not $passed) { throw "Unexpected fault test result: $dir`n$($output -join "`n")" }
    [ordered]@{ case=$case[0]; passed=$passed; exitCode=$exit; expectedFailure=$case[3]; output=$output }
}
[ordered]@{ passed=$true; nativeUnityExecution=$false; realLoopbackUdp=$true; cases=@($results); evidence=$out } |
    ConvertTo-Json -Depth 6 | Tee-Object -FilePath (Join-Path $out 'result.json')
