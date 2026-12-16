#requires -Version 7.0
# #371 / #949 offline narrow regression: compiles the specified real keybullet source
# with explicit shape stubs. It never starts the game and never deploys anything.
param([string]$OutputDirectory = '', [string]$SourcePath = '')
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
if ($OutputDirectory -and -not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE_TEMP_PATH' }
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $tempRoot ('keybullet-fade-' + [guid]::NewGuid().ToString('N')) }
if (-not $run.StartsWith($tempRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_ABSOLUTE_TEMP_PATH' }
if (Test-Path -LiteralPath $run) {
    if (@(Get-ChildItem -LiteralPath $run -Force).Count -ne 0) { throw ('OUTPUT_NOT_FRESH: ' + $run) }
} else {
    $null = New-Item -ItemType Directory -Path $run
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$source = if ($SourcePath) { [IO.Path]::GetFullPath($SourcePath) } else { Resolve-EtgmSrc $project 'EtgMultiplayerEnemyFormKeybullet.cs' }
$test = Join-Path $PSScriptRoot 'KeybulletFadeTests.cs'
$exe = Join-Path $run 'KeybulletFadeTests.exe'
$sources = @($source, $test)
$compileCommand = @($csc, '/nologo', '/noconfig', '/langversion:5', '/codepage:65001', '/target:exe', ('/out:' + $exe)) + $sources
$compileOutput = & $csc /nologo /noconfig /langversion:5 /codepage:65001 /target:exe ('/out:' + $exe) $sources 2>&1
$compileExit = $LASTEXITCODE
$result = [ordered]@{
    nativeUnityExecution = $false
    boundary = 'offline shape stubs only; not Unity rendering; no game launch or deployment'
    productSource = $source
    testSource = $test
    compileCommand = $compileCommand
    compileExitCode = $compileExit
    compileOutput = @($compileOutput | ForEach-Object { [string]$_ })
    runCommand = @($exe)
    runExitCode = $null
    runOutput = @()
    checks = $null
    failures = $null
    passed = $false
    outputDirectory = $run
}
function Save-Result { $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM }
if ($compileExit -ne 0) {
    Save-Result
    throw 'COMPILE_FAILED(KeybulletFade)'
}
$runOutput = & $exe 2>&1
$runExit = $LASTEXITCODE
$result['runExitCode'] = $runExit
$result['runOutput'] = @($runOutput | ForEach-Object { [string]$_ })
$joined = ($result['runOutput'] -join "`n")
$summary = [regex]::Matches($joined, '(?m)^Keybullet fade: (\d+) checks, (\d+) failures\.\s*$')
if ($summary.Count -eq 1) {
    $result['checks'] = [int]$summary[0].Groups[1].Value
    $result['failures'] = [int]$summary[0].Groups[2].Value
}
$result['passed'] = ($runExit -eq 0 -and $result['failures'] -eq 0)
Save-Result
Write-Output ('OUTPUT_DIRECTORY=' + $run)
Write-Output ('RESULT=' + (Join-Path $run 'result.json'))
if ($runExit -ne 0) { throw 'TEST_FAILED(KeybulletFade)' }
