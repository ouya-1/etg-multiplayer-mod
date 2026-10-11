param([string]$OutputRoot = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path $PSScriptRoot -Parent
$game = Split-Path $project -Parent
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'local/sync-implementation-20261009-084000' }
$root = (Resolve-Path -LiteralPath $OutputRoot).Path
$out = Join-Path $root ('audio-pose-native-contract-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$source = Join-Path $out 'AuthoredAudioPoseNativeContractTests.cs'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioPoseNativeContractTests.cs') -Destination $source
Copy-Item -LiteralPath $PSCommandPath -Destination $out
$cecil = Join-Path $game 'BepInEx/core/Mono.Cecil.dll'
Copy-Item -LiteralPath $cecil -Destination $out
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319/csc.exe"
$exe = Join-Path $out 'AuthoredAudioPoseNativeContractTests.exe'
$arguments = @('-nologo','-noconfig','-utf8output','-langversion:5',"-out:$exe","-r:$cecil",$source)
@(& $compiler @arguments 2>&1 | ForEach-Object { "$_" }) |
    Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
$compileExit = $LASTEXITCODE
$native = @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll') | ForEach-Object { Join-Path $game "EtG_Data/Managed/$_" }
$exit = $null
if ($compileExit -eq 0) {
    $raw = @(& $exe @native 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    $raw | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
    $raw | Where-Object { $_ -match '^(PASS|FAIL|SUMMARY)' } | Write-Output
}
$files = @(Get-ChildItem -LiteralPath $out -File | ForEach-Object FullName) + @($compiler,$cecil) + $native
$hashes = @($files | ForEach-Object {
    $f = Get-Item -LiteralPath $_
    [ordered]@{ path=$f.FullName;size=$f.Length;sha256=(Get-FileHash -LiteralPath $f.FullName).Hash }
})
[ordered]@{status=$(if ($compileExit -eq 0 -and $exit -eq 0) {'PASS'} else {'FAIL'});
    compileExit=$compileExit;testExit=$exit;command=@($compiler)+$arguments;runCommand=@($exe)+$native;
    hashes=$hashes;nativeUnityExecution=$false;scope='Real game managed IL only; no native queue timing or audible-playback proof.'} |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "POSE_NATIVE_CONTRACT $out"
if ($compileExit -ne 0 -or $exit -ne 0) { throw 'Native audio pose contract failed; evidence retained.' }
