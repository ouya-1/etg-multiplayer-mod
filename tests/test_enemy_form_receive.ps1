#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)
$ErrorActionPreference = 'Stop'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE_TEMP_PATH' }
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_ABSOLUTE_TEMP_PATH' }
if (Test-Path -LiteralPath $run) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $run
$source = [IO.Path]::GetFullPath($SourceDirectory)
$protocol = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerProtocol.cs'))
$constants = foreach ($name in @('EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload', 'Magic')) {
    $matches = [regex]::Matches($protocol, '(?m)^        public const \w+ ' + $name + ' = [^;]+;')
    if ($matches.Count -ne 1) { throw "PROTOCOL_CONSTANT_NOT_UNIQUE: $name" }
    $matches[0].Value
}
$stub = Join-Path $run 'WireProtocolStub.cs'
('namespace EtgMultiplayer { public static class WireProtocol {' + ($constants -join "`n") + '} }') |
    Set-Content -LiteralPath $stub -Encoding utf8NoBOM
$sources = @(
    (Join-Path $source 'EtgMultiplayerEnemyForm.cs'),
    (Join-Path $source 'EtgMultiplayerEnemyFormKeybullet.cs'),
    (Join-Path $source 'EtgMultiplayerEnemyFormWire.cs'),
    (Join-Path $source 'EtgMultiplayerProjectileWire.cs'),
    (Join-Path $PSScriptRoot 'KeybulletFadeTests.cs'),
    (Join-Path $PSScriptRoot 'EnemyFormReceiveTests.cs'),
    $stub
)
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'EnemyFormReceiveTests.exe'
$compileArgs = @('/nologo', '/noconfig', '/langversion:5', '/codepage:65001', '/target:exe',
    ('/reference:' + (Join-Path (Split-Path -Parent $csc) 'System.dll')),
    ('/reference:' + (Join-Path (Split-Path -Parent $csc) 'System.Core.dll')),
    '/define:ENEMY_FORM_RECEIVER', '/main:EnemyFormReceiveTestsRunner', ('/out:' + $exe)) + $sources
$compileOutput = @(& $csc @compileArgs 2>&1 | ForEach-Object { [string]$_ })
$compileExit = $LASTEXITCODE
$result = [ordered]@{
    boundary = 'full Form, Keybullet and wire sources with shape stubs; no Unity rendering or game execution'
    sourceDirectory = $source
    compileCommand = @($csc) + $compileArgs
    compileExitCode = $compileExit
    compileOutput = $compileOutput
    runCommand = @($exe)
    runExitCode = $null
    runOutput = @()
    checks = $null
    failures = $null
    passed = $false
}
if ($compileExit -eq 0) {
    $result.runOutput = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
    $result.runExitCode = $LASTEXITCODE
    $summary = [regex]::Match(($result.runOutput -join "`n"), 'Enemy form receive: (\d+) checks, (\d+) failures\.')
    if ($summary.Success) {
        $result.checks = [int]$summary.Groups[1].Value
        $result.failures = [int]$summary.Groups[2].Value
    }
    $result.passed = $result.runExitCode -eq 0 -and $summary.Success -and $result.failures -eq 0
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
$compileOutput
$result.runOutput
Write-Output "RESULT=$run/result.json"
if ($compileExit -ne 0) { throw 'COMPILE_FAILED(EnemyFormReceive)' }
if (-not $result.passed) { throw 'TEST_FAILED(EnemyFormReceive)' }
