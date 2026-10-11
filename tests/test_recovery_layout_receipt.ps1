param([string]$SourceDirectory = '', [string]$OutputRoot = '', [string]$Label = 'current')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
if ($Label -notmatch '^[A-Za-z0-9-]{1,16}$') { throw 'Invalid evidence label.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'local' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$OutputRoot = (Resolve-Path -LiteralPath $OutputRoot).Path
$out = Join-Path $OutputRoot ('lr-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputRoot = Join-Path $out 'inputs'
if ((Join-Path $inputRoot 'LayoutProductMembers.cs.identity.json').Length -ge 260) {
    throw 'Legacy Windows path limit exceeded.'
}
if (Test-Path -LiteralPath $out) { throw "Refusing to overwrite evidence: $out" }
New-Item -ItemType Directory -Path $inputRoot | Out-Null
function Identity([string]$path) {
    $file = Get-Item -LiteralPath $path
    return [ordered]@{ path = $file.FullName; size = $file.Length; sha256 = (Get-FileHash -LiteralPath $path).Hash }
}
$sources = @('EtgMultiplayerSession.cs', 'EtgMultiplayerGenerationAuthority.cs', 'EtgMultiplayerMod.cs',
    'EtgMultiplayerIdentity.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerMeterWire.cs', 'EtgMultiplayerReliableStream.cs')
$manifest = @()
foreach ($name in $sources + @('RecoveryLayoutReceiptTests.cs', 'test_recovery_layout_receipt.ps1')) {
    $original = if ($name -in $sources) { Join-Path $SourceDirectory $name } else { Join-Path $PSScriptRoot $name }
    $snapshot = Join-Path $inputRoot $name
    Copy-Item -LiteralPath $original -Destination $snapshot
    $manifest += [ordered]@{ original = Identity $original; snapshot = Identity $snapshot }
}
$extractor = Join-Path $project 'tools\extract_product_members.ps1'
$extractorSnapshot = Join-Path $inputRoot 'extract_product_members.ps1'
Copy-Item -LiteralPath $extractor -Destination $extractorSnapshot
$manifest += [ordered]@{ original = Identity $extractor; snapshot = Identity $extractorSnapshot }
$manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$projected = Join-Path $inputRoot 'LayoutProductMembers.cs'
& $extractor -Source $inputRoot -Out $projected -Members @{
    'EtgMultiplayerSession.cs' = @('PeerTimeout', 'DiscardConnectionWork')
    'EtgMultiplayerMod.cs' = @('Magic', 'MaxPeers')
    'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
    'EtgMultiplayerGenerationAuthority.cs' = @('MsgGenAuthority', 'GenAuthorityHeaderSize', 'GenAuthorityChunkBytes',
        'GenAuthoritySendState', 'TickGenAuthorityBroadcast', 'GenAuthorityPeerWaiting',
        'TickGenAuthorityLegacyBroadcast', 'BuildGenAuthorityPacket')
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'RecoveryLayoutReceiptTests.exe'
$compiled = @($projected) + @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerMeterWire.cs',
    'EtgMultiplayerReliableStream.cs', 'RecoveryLayoutReceiptTests.cs' | ForEach-Object { Join-Path $inputRoot $_ })
$arguments = @('/nologo', '/utf8output', '/langversion:5', "/out:$exe") + $compiled
$result = [ordered]@{
    status = 'INCOMPLETE'; compileCommand = @($compiler) + $arguments; compiler = Identity $compiler
    compiledInputs = @($compiled | ForEach-Object { Identity $_ }); nativeUnityExecution = $false
    admissionExecution = 'fixture'; transportExecution = 'fixture'
    cleanupExecution = 'projected-product'; schedulerExecution = 'projected-product'
}
try {
    $compileLog = @(& $compiler @arguments 2>&1 | ForEach-Object { [string]$_ })
    $result.compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
    $result.compileLog = Identity (Join-Path $out 'compile.log')
    if ($result.compileExit -ne 0) {
        $compileLog | Write-Output
        throw 'Recovery layout receipt fixture compilation failed.'
    }
    $result.executable = Identity $exe; $result.testCommand = @($exe)
    $testLog = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
    $result.testExit = $LASTEXITCODE
    $testLog | Set-Content -LiteralPath (Join-Path $out 'tests.log') -Encoding utf8
    $result.testLog = Identity (Join-Path $out 'tests.log')
    $testLog | Write-Output
    $summaries = @($testLog | Where-Object { $_ -match '^RECOVERY-LAYOUT checks=(\d+) failures=(\d+) ' })
    if ($summaries.Count -ne 1) { throw 'Missing unique recovery layout receipt summary.' }
    [void]($summaries[0] -match '^RECOVERY-LAYOUT checks=(\d+) failures=(\d+) ')
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    $result.status = if ($result.testExit -eq 0 -and $result.failures -eq 0) { 'PASS_OFFLINE_NOT_NATIVE' } else { 'COUNTEREXAMPLES' }
}
finally {
    $result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    Write-Output "RESULT $out"
}
if ($result.testExit -ne 0) { exit 1 }
