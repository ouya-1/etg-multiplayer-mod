param(
    [Parameter(Mandatory)][string]$Out,
    [string]$Source = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;nativeUnityExecution=$false;window='NOT_USED'
    boundary='Actual product BigShotgun presentation class and wire; Unity GameObject/Transform/sprite/material, EnemyDatabase template lookup and SDK send are explicit fixture boundaries; no game, Harmony install, pixel, Steam or network execution'
}
try {
    $revision = [regex]::Match([IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerProtocol.cs')),
        '(?m)^\s*public const byte Revision = (\d+);')
    if (-not $revision.Success) { throw 'Actual wire revision missing.' }
    $identity = [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerIdentity.cs'))
    $protocolRevision = [regex]::Match($identity, 'private const byte ProtocolRevision = WireProtocol\.Revision;')
    if (-not $protocolRevision.Success) { throw 'Product ProtocolRevision alias changed.' }
    $sources = @(
        Join-Path $Out 'Protocol.cs'
        Join-Path $Out 'Wire.cs'
        Join-Path $Out 'Presentation.cs'
        Join-Path $PSScriptRoot 'BigShotgunPresentationFixture.cs'
    )
    [IO.File]::WriteAllText($sources[0], 'namespace EtgMultiplayer { internal static class WireProtocol { internal const byte Revision = ' +
        $revision.Groups[1].Value + '; internal const byte ScopeFloor = 2; internal const uint Magic = 0x4D475445; } }',
        [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath (Join-Path $Source 'EtgMultiplayerBigShotgunWire.cs') -Destination $sources[1]
    Copy-Item -LiteralPath (Join-Path $Source 'EtgMultiplayerBigShotgunPresentation.cs') -Destination $sources[2]
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $Out 'BigShotgunPresentationFixture.exe'
    $arguments = @('/nologo', '/utf8output', '/langversion:5', '/define:PRESENTATION_FIXTURE', "/out:$exe") + $sources
    $result.compiler = $csc
    $result.compileCommand = @($csc) + $arguments
    $compile = @(& $csc @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw 'Compilation failed; not a behavioral result.' }
    $output = @(& $exe 2>&1)
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $summary = @($output | Where-Object { $_ -match '^BIG_SHOTGUN_PRESENTATION checks=(\d+) failures=(\d+)$' })
    if ($summary.Count -ne 1) { throw 'Missing complete presentation summary.' }
    $null = $summary[0] -match '^BIG_SHOTGUN_PRESENTATION checks=(\d+) failures=(\d+)$'
    $result.checks = [int]$Matches[1]
    $result.failures = [int]$Matches[2]
    $result.outcomes = @($output | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    if ($result.checks -eq 0 -or $result.testExit -ne 0 -or $result.failures -ne 0) { throw 'Presentation fixture failed.' }
    $result.status = 'PASS_OFFLINE_PRESENTATION_NOT_NATIVE'
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.failure = $_.Exception.ToString()
    throw
} finally {
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    Write-Output ("BIG_SHOTGUN_PRESENTATION status={0} checks={1} failures={2} out={3}" -f
        $result.status, $result.checks, $result.failures, $Out)
}
