param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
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
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransportPolicy.cs')
if (Test-Path -LiteralPath (Join-Path $Source 'EtgMultiplayerPlayerShotProduction.cs')) {
    $names += 'EtgMultiplayerPlayerShotProduction.cs'
}
$inputs = @(foreach ($name in $names) { Join-Path $Source $name })
$inputs += @($PSCommandPath, (Join-Path $PSScriptRoot 'PlayerShotProductionTests.cs'))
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
    boundary='fixture native objects, resource database, identity registry, transport admission, clock and network DTO'
    codecRevision=241
    invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path;windir=$env:WINDIR}
}
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $Out 'player-shot-production.exe'
    $arguments = @('/nologo', '/utf8output', '/langversion:5', '/optimize-', "/out:$exe",
        "/reference:$(Join-Path $Out '0Harmony.dll')")
    $arguments += @(foreach ($name in $names + @('PlayerShotProductionTests.cs')) { Join-Path $Out $name })
    $result.compiler = Identity $csc
    $result.compiledInputs = @(foreach ($name in $names + @('PlayerShotProductionTests.cs')) {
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
    foreach ($input in $manifest) {
        if ((Get-FileHash -LiteralPath $input.source).Hash -cne $input.sha256 -or
            (Get-FileHash -LiteralPath $input.snapshot).Hash -cne $input.sha256) {
            throw "Input changed during execution: $($input.source)"
        }
    }
    if ($result.checks -eq 0 -or $result.summary.Count -ne 1 -or
        $result.testExit -ne [int][bool]$ExpectFailure -or
        ([bool]$ExpectFailure -ne ($result.failures.Count -gt 0))) {
        throw "Unexpected product path outcome: $Out\test.log"
    }
    $result.status = 'PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE'
    Write-Output ("PLAYER_SHOT_PRODUCTION checks={0} failures={1} expectedFailure={2} out={3}" -f
        $result.checks, $result.failures.Count, [bool]$ExpectFailure, $Out)
}
catch {
    $result.failure = $_.Exception.ToString()
    throw
}
finally {
    $result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
