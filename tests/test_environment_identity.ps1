param([string]$SourceDirectory, [string]$OutputRoot, [string]$Label = 'current')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
if ($Label -notmatch '\A[A-Za-z0-9-]{1,16}\z') { throw 'Invalid evidence label.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'local\sync-implementation-20261009-084000' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$OutputRoot = (Resolve-Path -LiteralPath $OutputRoot).Path
$out = Join-Path $OutputRoot ('ei-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = (New-Item -ItemType Directory -Path (Join-Path $out 'inputs')).FullName
function Identity([string]$Path) {
    $file = Get-Item -LiteralPath $Path
    return [ordered]@{ path=$file.FullName; size=$file.Length; sha256=(Get-FileHash -LiteralPath $file.FullName).Hash }
}
$extractor = Join-Path $project 'tools\extract_product_members.ps1'
$manifest = foreach ($path in @((Join-Path $SourceDirectory 'EtgMultiplayerEnvironment.cs'),
    (Join-Path $PSScriptRoot 'EnvironmentIdentityTests.cs'), $PSCommandPath, $extractor)) {
    $snapshot = Join-Path $inputs (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    $original = Identity $path
    $frozen = Identity $snapshot
    if ($original.sha256 -cne $frozen.sha256) { throw 'Input freeze mismatch.' }
    [ordered]@{original=$original;snapshot=$frozen}
}
$manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$members = @('EnvironmentMinor','EnvironmentMajor','EnvironmentObject','EnvironmentTableSpawn','EnvironmentChest','EnvironmentTrap',
    'EnvironmentIndexCapacity','EnvironmentMissingCacheCapacity','EnvironmentMissingCacheSeconds',
    'EnvironmentIndexRebuildSeconds','EnvironmentFrozenIdCapacity','FrozenEnvironmentId',
    'environmentFrozenIdByInstance','environmentSceneObjects','EnvironmentId','FrozenEnvironmentIdOf','FreezeEnvironmentId',
    'PruneFrozenEnvironmentIds','ComputeEnvironmentId','SearchEnvironmentLists','IsLiveEnvironmentTarget',
    'IndexEnvironmentObject','FindEnvironmentObject')
$projected = Join-Path $inputs 'EnvironmentProductMembers.cs'
& $extractor -Source $inputs -Out $projected -Members @{'EtgMultiplayerEnvironment.cs'=$members}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $out 'EnvironmentIdentityTests.exe'
$compiled = @($projected,(Join-Path $inputs 'EnvironmentIdentityTests.cs'))
$arguments = @('/nologo','/utf8output','/langversion:5',"/out:$exe") + $compiled
$result = [ordered]@{status='INCOMPLETE';compiler=(Identity $compiler);compileCommand=@($compiler)+$arguments;
    compiledInputs=@($compiled | ForEach-Object { Identity $_ });nativeUnityExecution=$false;
    nativeExecution='fixture';sceneScanExecution='fixture';kickableBindingExecution='fixture';transportExecution='fixture';
    identityExecution='projected-product';projection=(Identity "$projected.identity.json")}
try {
    $compile = @(& $compiler @arguments 2>&1 | ForEach-Object { [string]$_ })
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
    $result.compileLog = Identity (Join-Path $out 'compile.log')
    if ($result.compileExit -ne 0) { $compile | Write-Output; throw 'Environment identity fixture compilation failed.' }
    $result.executable = Identity $exe
    $result.testCommand = @($exe)
    $lines = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
    $result.testExit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $out 'tests.log') -Encoding utf8
    $result.testLog = Identity (Join-Path $out 'tests.log')
    $lines | Write-Output
    $summary = @($lines | Where-Object { $_ -match '\AENVIRONMENT-IDENTITY checks=(\d+) failures=(\d+) ' })
    if ($summary.Count -ne 1) { throw 'Missing unique environment identity summary.' }
    [void]($summary[0] -match '\AENVIRONMENT-IDENTITY checks=(\d+) failures=(\d+) ')
    $result.checks = [int]$Matches[1]
    $result.failures = [int]$Matches[2]
    $result.status = if ($result.testExit -eq 0 -and $result.failures -eq 0) { 'PASS_OFFLINE_NOT_NATIVE' } else { 'COUNTEREXAMPLES' }
}
finally {
    $result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    Write-Output "RESULT $out"
}
if ($result.testExit -ne 0) { exit 1 }
