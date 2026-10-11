param([Parameter(Mandatory)][string]$ProductPath)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path $PSScriptRoot -Parent
$game = Split-Path $project -Parent
$product = (Resolve-Path -LiteralPath $ProductPath).Path
$out = Join-Path $project ('local/sync-implementation-20261009-084000/goop-step-native-il-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$source = Join-Path $out 'GoopStepNativeIlTests.cs'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'GoopStepNativeIlTests.cs') -Destination $source
Copy-Item -LiteralPath $PSCommandPath -Destination $out
$core = Join-Path $game 'BepInEx/core'
$managed = Join-Path $game 'EtG_Data/Managed'
foreach ($name in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')) {
    Copy-Item -LiteralPath (Join-Path $core $name) -Destination $out
}
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$exe = Join-Path $out 'GoopStepNativeIlTests.exe'
$arguments = @('-nologo','-noconfig','-utf8output','-langversion:5',"-out:$exe",
    "-r:$(Join-Path $out '0Harmony.dll')","-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.Core.dll",$source)
$log = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
Set-Content -LiteralPath (Join-Path $out 'compile.log') -Value $log -Encoding utf8
$exit = $null
if ($compileExit -eq 0) {
    $log = @(& $exe $product $managed $core 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    Set-Content -LiteralPath (Join-Path $out 'run.log') -Value $log -Encoding utf8
}
$log | Write-Output
function Identity($path) {
    $f = Get-Item -LiteralPath $path
    [ordered]@{path=$f.FullName;size=$f.Length;sha256=(Get-FileHash -LiteralPath $f.FullName).Hash}
}
[ordered]@{status=$(if ($compileExit -eq 0 -and $exit -eq 0) {'PASS'} else {'FAIL'});
    compileExit=$compileExit;testExit=$exit;command=@($compiler)+$arguments;runCommand=@($exe,$product,$managed,$core);
    hashes=@(@(Get-ChildItem -LiteralPath $out -File | ForEach-Object FullName)+@($compiler,$product)+
        @(Get-ChildItem -LiteralPath $managed,$core -Filter '*.dll' -File | ForEach-Object FullName) | ForEach-Object { Identity $_ });
    nativeUnityExecution=$false} | ConvertTo-Json -Depth 8 |
    Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "GOOP_STEP_NATIVE_IL $out"
if ($compileExit -ne 0 -or $exit -ne 0) { throw 'Goop native IL verification failed; evidence retained.' }
