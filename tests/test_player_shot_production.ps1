param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [int]$ExpectedProtocol = 0,
    [switch]$ExpectFailure
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$null = New-Item -ItemType Directory -Path $Out
function Identity([string]$Path) {
    [ordered]@{path=$Path;sha256=(Get-FileHash -LiteralPath $Path).Hash}
}
$names = @('EtgMultiplayerPlayerShots.cs', 'EtgMultiplayerPlayerShotLease.cs',
    'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerAllocA1Pilot.cs',
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransportPolicy.cs',
    'EtgMultiplayerProjectileMotion.cs', 'EtgMultiplayerNpcOxSourceWire.cs',
    'EtgMultiplayerNpcTutorialWire.cs', 'EtgMultiplayerBigShotgunWire.cs')
if (Test-Path -LiteralPath (Join-Path $Source 'EtgMultiplayerPlayerShotProduction.cs')) {
    $names += 'EtgMultiplayerPlayerShotProduction.cs'
}
$inputs = @(foreach ($name in $names) { Join-Path $Source $name })
$fixtures = @('PlayerShotProductionTests.cs', 'PlayerShotOwnerTransitionTests.cs', 'PlayerShotWorldChannelTests.cs',
    'PlayerShotMotionTests.cs', 'PlayerShotProductionAuditTests.cs')
$inputs += @($PSCommandPath) + @(foreach ($name in $fixtures) { Join-Path $PSScriptRoot $name })
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$libraries = @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')
$inputs += @(foreach ($name in $libraries) { Join-Path $core $name })
$manifest = @(foreach ($path in $inputs) {
    $snapshot = Join-Path $Out (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [ordered]@{source=$path;snapshot=$snapshot;sha256=(Get-FileHash -LiteralPath $snapshot).Hash}
})
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
    nativeUnityExecution=$false;harmonyExecution=$false;projection='none; complete product source files'
    boundary='Harmony patches CLR fixture methods, not Unity/game methods; fixture native objects, resources, identity, admission, clock, network DTO and world projectile registries; no world producer or reflection authority execution'
    codecRevision=$null;expectedProtocol=$ExpectedProtocol
    invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path;windir=$env:WINDIR}
}
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $Out 'player-shot-production.exe'
    $arguments = @('/nologo', '/utf8output', '/langversion:5', '/optimize-', "/out:$exe",
        "/reference:$(Join-Path $Out '0Harmony.dll')")
    if ([IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerProtocol.cs')) -match '\bclass\s+ShotRecordLayout\b') { $arguments += '/define:SHOT_LAYOUT_380' }
    $arguments += @(foreach ($name in $names + $fixtures) { Join-Path $Out $name })
    $result.compiler = Identity $csc
    $result.compiledInputs = @(foreach ($name in $names + $fixtures) {
        Identity (Join-Path $Out $name)
    })
    $result.compileCommand = @($csc) + $arguments
    $compile = @(& $csc @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw "Compilation failed: $Out\compile.log" }
    $result.executable = Identity $exe
    $output = @(& $exe 2>&1)
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $result.summary = @($output | Where-Object { $_ -match '^PLAYER-SHOT-PRODUCTION ' })
    $result.harmonyExecution = @($output | Where-Object { $_ -eq 'PASS owner-install-fixture-hooks' }).Count -eq 1
    if ($result.summary.Count -eq 1 -and $result.summary[0] -match ' protocol=(\d+)$') {
        $result.codecRevision = [int]$Matches[1]
    }
    foreach ($input in $manifest) {
        if ((Get-FileHash -LiteralPath $input.source).Hash -cne $input.sha256 -or
            (Get-FileHash -LiteralPath $input.snapshot).Hash -cne $input.sha256) {
            throw "Input changed during execution: $($input.source)"
        }
    }
    if ($result.checks -eq 0 -or $result.summary.Count -ne 1 -or $null -eq $result.codecRevision -or
        ($ExpectedProtocol -gt 0 -and $result.codecRevision -ne $ExpectedProtocol) -or
        $result.testExit -ne [int][bool]$ExpectFailure -or
        ([bool]$ExpectFailure -ne ($result.failures.Count -gt 0))) {
        throw "Unexpected product path outcome: $Out\test.log"
    }
    $result.status = if ($result.testExit -eq 0 -and $result.failures.Count -eq 0) {
        'PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE'
    } else { 'FAIL_ACTUAL_PRODUCT_PATH' }
    Write-Output ("PLAYER_SHOT_PRODUCTION checks={0} failures={1} expectedFailure={2} out={3}" -f
        $result.checks, $result.failures.Count, [bool]$ExpectFailure, $Out)
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.failure = $_.Exception.ToString()
    throw
}
finally {
    $result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
