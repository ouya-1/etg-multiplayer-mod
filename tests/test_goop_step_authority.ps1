param([string]$SourceDirectory = '', [string]$Label = 'current', [string]$GameDirectory = '', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path $PSScriptRoot -Parent
$game = if ($GameDirectory) { (Resolve-Path -LiteralPath $GameDirectory).Path } else { Split-Path $project -Parent }
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $project ('local/sync-implementation-20261009-084000/goop-step-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
if (Test-Path -LiteralPath $out) { throw 'Output directory already exists.' }
$inputs = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$paths = @((Join-Path $sourceRoot 'EtgMultiplayerGoop.cs'), (Join-Path $PSScriptRoot 'GoopStepAuthorityTests.cs'),
    $PSCommandPath, (Join-Path $project 'tools/extract_product_members.ps1'))
foreach ($path in $paths) { Copy-Item -LiteralPath $path -Destination $inputs.FullName }
$members = Join-Path $out 'ProductMembers.cs'
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $inputs.FullName -Out $members `
    -Usings @('HarmonyLib','System.Reflection','System.Reflection.Emit') -Members @{
        'EtgMultiplayerGoop.cs' = @('InstallGoopHooks','GoopEffectPostfix','GoopIgniteCellPostfix',
            'GoopEffectAllowed','GoopEffectPrefix','GoopProcessActorPrefix',
            '?GoopPlayerStepAllowed','?GoopPlayerStepTranspiler')
    }
$core = Join-Path $game 'BepInEx/core'
$dependencies = @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')
foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $name) -Destination $out }
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$exe = Join-Path $out 'GoopStepAuthorityTests.exe'
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$arguments = @('-nologo','-noconfig','-utf8output','-langversion:5','-optimize+',
    "-out:$exe","-r:$(Join-Path $out '0Harmony.dll')","-r:$(Join-Path $out 'Mono.Cecil.dll')",
    "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.dll",
    "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.Core.dll",
    $members,(Join-Path $inputs.FullName 'GoopStepAuthorityTests.cs'),(Join-Path $sourceRoot 'EtgMultiplayerGoopWire.cs'))
$log = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
Set-Content -LiteralPath (Join-Path $out 'compile.log') -Value $log -Encoding utf8
$testExit = $null
if ($compileExit -eq 0) {
    $log = @(& $exe $native 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    Set-Content -LiteralPath (Join-Path $out 'run.log') -Value $log -Encoding utf8
}
$log | Where-Object { $_ -match '^(PASS|FAIL|SUMMARY)' -or $compileExit -ne 0 } | Write-Output
function Identity($path) {
    $file = Get-Item -LiteralPath $path
    [ordered]@{path=$file.FullName;size=$file.Length;sha256=(Get-FileHash -LiteralPath $file.FullName).Hash}
}
[ordered]@{status=$(if ($compileExit -eq 0 -and $testExit -eq 0) {'PASS'} else {'FAIL'});
    compileExit=$compileExit;testExit=$testExit;command=@($compiler)+$arguments;runCommand=@($exe,$native);
    inputs=@($paths | ForEach-Object { Identity $_ });
    hashes=@(@(Get-ChildItem -LiteralPath $out -File -Recurse | ForEach-Object FullName)+@($compiler,$native) | ForEach-Object { Identity $_ });
    nativeUnityExecution=$false;actualHarmony=$true} |
    ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "GOOP_STEP $out"
if ($compileExit -ne 0 -or $testExit -ne 0) { throw 'Goop step authority regression failed; evidence retained.' }
