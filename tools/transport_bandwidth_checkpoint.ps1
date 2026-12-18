param(
    [string]$BeforeSource = 'local/transport-bandwidth-20261009-141500-000/before-src',
    [string]$BuildResult = 'local/sync-implementation-20261009-084000/build-bandwidth122-20261009-142000/result.json'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$out = Join-Path $project "local/transport-bandwidth-$stamp"
if (Test-Path -LiteralPath $out) { throw 'Evidence directory already exists.' }
New-Item -ItemType Directory -Path $out | Out-Null
function Identity($path) {
    $file = Get-Item -LiteralPath $path
    [ordered]@{ path = $file.FullName; size = $file.Length; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
}
function WriteJson($path, $value) {
    if (Test-Path -LiteralPath $path) { throw "Evidence already exists: $path" }
    $value | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath $path -Encoding utf8
}
$before = (Resolve-Path -LiteralPath (Join-Path $project $BeforeSource)).Path
$build = Get-Content -LiteralPath (Join-Path $project $BuildResult) -Raw | ConvertFrom-Json
if ($build.compileExit -ne 0) { throw 'Candidate build did not pass.' }
foreach ($source in $build.sources) {
    if ((Get-FileHash -LiteralPath $source.path -Algorithm SHA256).Hash -ne $source.sha256) {
        throw "Candidate source no longer matches build: $($source.path)"
    }
}
$commands = @()
$outputs = @{}
foreach ($phase in @('before', 'after')) {
    $relativeDestination = "build/next-round/bandwidth-$phase-$stamp"
    $destination = Join-Path $project $relativeDestination
    $arguments = @('-OutputDirectory', $relativeDestination)
    if ($phase -eq 'before') {
        $arguments += @('-TransportSource', [IO.Path]::GetRelativePath($project, (Join-Path $before 'EtgMultiplayerSteamSocketsTransport.cs')))
    }
    $shell = (Get-Process -Id $PID).Path
    $runner = Join-Path $project 'etg-test-lab/support/steam-sockets/run_s3_02_managed.ps1'
    $output = & $shell -NoProfile -File $runner @arguments 2>&1
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out "$phase-command.log") -Encoding utf8
    $commands += [ordered]@{ command = @($shell, '-NoProfile', '-File', $runner) + $arguments; exit = $code }
    $expectedExit = if ($phase -eq 'before') { 1 } else { 0 }
    if ($code -ne $expectedExit) { throw "Unexpected $phase fixture exit: $code" }
    $result = Get-Content -LiteralPath (Join-Path $destination 'results.json') -Raw | ConvertFrom-Json
    $expectedFailed = if ($phase -eq 'before') { 6 } else { 0 }
    if ($result.failed -ne $expectedFailed -or $result.blocked -ne 0) { throw "Unexpected $phase test result" }
    foreach ($id in @('A67', 'A68', 'A69', 'A70', 'A71', 'A72')) {
        $test = @($result.cases | Where-Object id -eq $id)
        $expectedStatus = if ($phase -eq 'before') { 'FAIL' } else { 'PASS' }
        if ($test.Count -ne 1 -or $test[0].status -ne $expectedStatus) { throw "Missing or mismatched $id" }
    }
    $outputs[$phase] = [ordered]@{ directory = $destination; passed = $result.passed; failed = $result.failed
        files = @(Get-ChildItem -LiteralPath $destination -File -Recurse | Sort-Object FullName | ForEach-Object { Identity $_.FullName }) }
}
$reviewPath = Join-Path $out 'review.json'
$reviewCommand = @('-3.13', (Join-Path $project 'etg-test-lab/support/test_bandwidth_review.py'),
    '--before', $before, '--current', (Join-Path $project 'src'), '--out', $reviewPath)
$reviewOutput = & py @reviewCommand 2>&1
$reviewCode = $LASTEXITCODE
$commands += [ordered]@{ command = @('py') + $reviewCommand; exit = $reviewCode }
$reviewOutput | Set-Content -LiteralPath (Join-Path $out 'review-command.log') -Encoding utf8
if ($reviewCode -ne 0) { throw 'Source review failed.' }
$policyPath = Join-Path $project 'src/Networking/EtgMultiplayerTransportPolicy.cs'
$policy = [IO.File]::ReadAllText($policyPath)
$pattern = 'Row\((0x[0-9A-F]+), ChannelId\.(\w+), DeliveryKind\.(\w+), TransportPolicySource\.(\w+), "(Msg\w+)"\)'
$matches = [regex]::Matches($policy, $pattern)
if ($matches.Count -ne 145) { throw 'Unexpected opcode policy count.' }
$index = @(foreach ($match in $matches) {
    $name = $match.Groups[5].Value
    $candidate = $name -in @('MsgCheckpoint', 'MsgTemplateCatalog', 'MsgCoinBaseline', 'MsgGoopDefinitions', 'MsgGoopChunk')
    [ordered]@{
        id = 'transport-bandwidth:' + $match.Groups[1].Value
        opcode = $match.Groups[1].Value; name = $name
        channel = $match.Groups[2].Value; delivery = $match.Groups[3].Value
        source = Identity $policyPath
        line = ($policy.Substring(0, $match.Index) -split "`n").Count
        status = 'default-immediate-unapproved'; runtimePolicyChanged = $false
        proposal = if ($candidate) { 'investigate-individually-after-SDK-measurement' } else { 'immediate-excluded-from-initial-trial' }
        reason = if ($candidate) { 'Potential repetitive baseline/catalog data; no causal or latency approval inferred.' }
            else { 'No proven safe deferral model for this type; channel name is not permission to delay.' }
        dependsOn = @('BW-01', 'BW-06', 'BW-02', 'individual-causal-regression')
    }
})
WriteJson (Join-Path $out 'opcode-index.json') $index
$proposal = Join-Path $PSScriptRoot 'transport_bandwidth_proposal.md'
Copy-Item -LiteralPath $proposal -Destination (Join-Path $out 'proposal.md')
$inputs = @($PSCommandPath, $proposal, (Join-Path $project $BuildResult),
    (Join-Path $project 'native/steamnet_bridge/src/etgm_steamnet_bridge.cpp'),
    (Join-Path $project 'native/steamnet_bridge/include/steam/steamnetworkingtypes.h'),
    (Join-Path $project 'native/steamnet_bridge/include/steam/isteamnetworkingsockets.h'),
    (Join-Path $project 'src/Networking/EtgMultiplayerSteamSocketsTransport.cs'), $policyPath,
    (Join-Path $project 'src/Networking/EtgMultiplayerSteamBridge.cs'),
    (Join-Path $project 'src/Networking/EtgMultiplayerProtocol.cs'),
    (Join-Path $project 'etg-test-lab/support/steam-sockets/AdapterTests.cs'))
WriteJson (Join-Path $out 'result.json') ([ordered]@{
    schema = 1; created = (Get-Date -Format o); protocol = 122; commands = $commands
    original = $outputs.before; candidate = $outputs.after; sourceReview = Identity $reviewPath
    opcodeIndex = Identity (Join-Path $out 'opcode-index.json'); proposal = Identity (Join-Path $out 'proposal.md')
    inputs = @($inputs | ForEach-Object { Identity $_ })
    productExecution = $true; nativeExecution = $false; deploy = $false
    verificationCeiling = 'Actual managed transport with fake native boundary; API compile and bounded source review. No bandwidth savings measured.'
    remaining = @('isolated native measurements', 'future versioned aggregation/compression/room-state/allowlist work',
        'all prior eight-group and full-inventory objectives; no gameplay item is closed here')
})
Write-Output "BANDWIDTH evidence=$out before=$($outputs.before.passed)/$($outputs.before.failed) after=$($outputs.after.passed)/$($outputs.after.failed) index=$($index.Count)"
