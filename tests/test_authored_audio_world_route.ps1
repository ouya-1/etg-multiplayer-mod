param([Parameter(Mandatory)][string]$Build, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$Build = (Resolve-Path -LiteralPath $Build).Path
$Out = [IO.Path]::GetFullPath($Out)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'local/sync-implementation-20261009-084000')) + '\'
if (!$Out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must use the implementation ledger' }
if (Test-Path -LiteralPath $Out) { throw "Evidence exists: $Out" }
$buildResult = Get-Content -LiteralPath $Build -Raw | ConvertFrom-Json
if ($buildResult.compileExit -ne 0 -or $buildResult.nativeRuntime) { throw 'Expected successful offline API build' }
foreach ($item in @($buildResult.artifact, $buildResult.compiler, $buildResult.response, $buildResult.log) + @($buildResult.references)) {
    if ((Get-FileHash -LiteralPath $item.path).Hash -cne $item.sha256) { throw "Build identity drift: $($item.path)" }
}
$null = New-Item -ItemType Directory -Path $Out
Copy-Item -LiteralPath $Build -Destination (Join-Path $Out 'build-result.json')
Copy-Item -LiteralPath $buildResult.artifact.path, $PSCommandPath, (Join-Path $PSScriptRoot 'AuthoredAudioWorldRouteTests.cs') -Destination $Out
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $Out 'AuthoredAudioWorldRouteTests.exe'
$compileArgs = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5',
    "-out:$exe",(Join-Path $Out 'AuthoredAudioWorldRouteTests.cs'))
$compileLog = @(& $compiler @compileArgs 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$compileLog | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8
$testExit = $null
$runArgs = @((Join-Path $Out 'EtgMultiplayerMod.dll'), (Join-Path $game 'EtG_Data/Managed'), (Join-Path $game 'BepInEx/core'))
if ($compileExit -eq 0) {
    $runLog = @(& $exe @runArgs 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    $runLog | Set-Content -LiteralPath (Join-Path $Out 'run.log') -Encoding utf8
}
function Identity([string]$path) {
    @{path=$path;sha256=(Get-FileHash -LiteralPath $path).Hash}
}
$hashes = @(Get-ChildItem -LiteralPath $Out -File | ForEach-Object { Identity $_.FullName })
$hashes += Identity $compiler
$loaded = @($runLog | ForEach-Object {
    if ($_ -match '^ASSEMBLY ([A-F0-9]{64}) (.+)$') { @{path=$Matches[2];sha256=$Matches[1]} }
})
@{compileExit=$compileExit;testExit=$testExit;build=(Identity $Build);hashes=$hashes;loadedAssemblies=$loaded;
    command=@($compiler)+$compileArgs;runCommand=@($exe)+$runArgs;nativeUnityExecution=$false;deployed=$false;
    scope='Complete candidate DLL: actual audio encoding, scope registry, inner validator, envelope codec and outer completeness entry. No plugin instance, Unity engine, Wwise, sockets, dispatch or gameplay execution.'} |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$compileLog | Write-Output
$runLog | Write-Output
if ($compileExit -ne 0 -or $testExit -ne 0) { throw 'Audio world route regression failed; evidence retained' }
