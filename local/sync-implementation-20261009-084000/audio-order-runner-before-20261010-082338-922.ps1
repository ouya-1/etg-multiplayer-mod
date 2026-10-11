param([string]$SourceDirectory = '', [string]$Label = 'candidate', [string]$OutputRoot = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if ($Label -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid label' }
if (!$OutputRoot) { $OutputRoot = Join-Path $project 'local' }
$OutputRoot = (Resolve-Path -LiteralPath $OutputRoot).Path
$out = Join-Path $OutputRoot ('authored-audio-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $out) { throw 'Evidence exists' }
$inputs = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$sources = @()
foreach ($name in @('EtgMultiplayerAuthoredAudioCapture.cs', 'EtgMultiplayerAuthoredAudioEmitterLease.cs')) {
    if (Test-Path -LiteralPath (Join-Path $SourceDirectory $name)) {
        Copy-Item -LiteralPath (Join-Path $SourceDirectory $name) -Destination $inputs.FullName
        $sources += Join-Path $inputs.FullName $name
    }
}
foreach ($name in @('EtgMultiplayerMod.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerSteamBridge.cs')) {
    Copy-Item -LiteralPath (Join-Path $SourceDirectory $name) -Destination $inputs.FullName
}
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $inputs.FullName `
    -Out (Join-Path $inputs.FullName 'ProductHook.cs') -Members @{ 'EtgMultiplayerMod.cs' = @('EnemyEnableHook') }
$sources += Join-Path $inputs.FullName 'ProductHook.cs'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioCaptureTests.cs'),(Join-Path $PSScriptRoot 'AuthoredAudioEmitterTests.cs'),(Join-Path $PSScriptRoot 'AuthoredAudioQuarantineTests.cs'),(Join-Path $PSScriptRoot 'AuthoredAudioListenerTests.cs'),(Join-Path $PSScriptRoot 'AuthoredAudioNativeIlTests.cs'),$PSCommandPath -Destination $inputs.FullName
$sources += Join-Path $inputs.FullName 'AuthoredAudioCaptureTests.cs'
$sources += Join-Path $inputs.FullName 'AuthoredAudioEmitterTests.cs'
$sources += Join-Path $inputs.FullName 'AuthoredAudioQuarantineTests.cs'
$sources += Join-Path $inputs.FullName 'AuthoredAudioListenerTests.cs'
$harmony = Join-Path (Split-Path -Parent $project) 'BepInEx/core/0Harmony.dll'
Copy-Item -LiteralPath $harmony -Destination $out
foreach ($dependency in @('Mono.Cecil.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll')) {
    Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $harmony) $dependency) -Destination $out
}
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $out 'AuthoredAudioCaptureTests.exe'
$args = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5','-optimize-',
    "-out:$exe","-r:$harmony") + $sources
$output = @(& $compiler @args 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
$testExit = $null
if ($compileExit -eq 0) {
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
}
$nativeExe = Join-Path $out 'AuthoredAudioNativeIlTests.exe'
$nativeArgs = @('-nologo','-noconfig','-utf8output','-langversion:5',"-out:$nativeExe",
    "-r:$(Join-Path $out 'Mono.Cecil.dll')",(Join-Path $inputs.FullName 'AuthoredAudioNativeIlTests.cs'))
$nativeOutput = @(& $compiler @nativeArgs 2>&1 | ForEach-Object { "$_" })
$nativeCompileExit = $LASTEXITCODE
$nativeOutput | Set-Content -LiteralPath (Join-Path $out 'native-compile.log') -Encoding utf8
$nativeExit = $null
$nativeInputs = @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll') | ForEach-Object {
    Join-Path (Split-Path -Parent $project) "EtG_Data/Managed/$_"
}
if ($nativeCompileExit -eq 0) {
    $nativeOutput = @(& $nativeExe @nativeInputs 2>&1 | ForEach-Object { "$_" })
    $nativeExit = $LASTEXITCODE
    $nativeOutput | Set-Content -LiteralPath (Join-Path $out 'native-il.log') -Encoding utf8
}
$hashes = @(Get-ChildItem -LiteralPath $out -File -Recurse | ForEach-Object {
    @{path=$_.FullName; sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}
})
$hashes += @{path=$compiler; sha256=(Get-FileHash -LiteralPath $compiler).Hash}
$hashes += @($nativeInputs | ForEach-Object { @{path=$_;sha256=(Get-FileHash -LiteralPath $_).Hash} })
@{compileExit=$compileExit;testExit=$testExit;source=$SourceDirectory;
    command=@($compiler)+$args;runCommand=$exe;hashes=$hashes;nativeUnityExecution=$false;
    nativeCompileExit=$nativeCompileExit;nativeExit=$nativeExit;
    nativeCompileCommand=@($compiler)+$nativeArgs;nativeRunCommand=@($nativeExe)+$nativeInputs;
    scope='Actual complete capture module, Harmony patch installation/transpiler, ring and Roslyn-extracted EnemyEnableHook. Unity objects, enemy roster storage/OnEnemyEnabled, four native caller bodies and AkSoundEngine.PostEvent are explicit stand-ins; listener Start/subscription/tag matching is a native-service fixture. No Wwise runtime or network playback. Baseline absent module leaves original native boundary calls unchanged.'} |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$output | Write-Output
$nativeOutput | Write-Output
Write-Output "AUDIO_OUTPUT $out"
if ($compileExit -ne 0 -or $testExit -ne 0 -or $nativeCompileExit -ne 0 -or $nativeExit -ne 0) {
    throw 'Authored audio capture regression failed; evidence retained'
}
