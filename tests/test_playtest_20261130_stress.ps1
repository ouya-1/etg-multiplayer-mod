$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$managed = Join-Path $game 'EtG_Data\Managed'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outDir = Join-Path $project 'build\stress-20261130'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$exe = Join-Path $outDir 'Playtest20261130StressTests.exe'
$modDll = Join-Path $project 'build\EtgMultiplayerMod.dll'

$refs = @(
    "$modDll",
    "$managed\Assembly-CSharp.dll",
    "$managed\Assembly-CSharp-firstpass.dll",
    "$managed\UnityEngine.dll",
    "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.Physics2DModule.dll",
    "$game\BepInEx\core\BepInEx.dll",
    "$game\BepInEx\core\0Harmony.dll"
) | ForEach-Object { "-r:$_" }

& $csc -nologo -utf8output -target:exe "-out:$exe" (Join-Path $PSScriptRoot 'Playtest20261130StressTests.cs') $refs
if ($LASTEXITCODE -ne 0) { throw "Stress test compile failed" }

# Copy required runtime DLLs next to exe so .NET resolves them cleanly
foreach ($dll in @(
    $modDll,
    "$managed\Assembly-CSharp.dll",
    "$managed\Assembly-CSharp-firstpass.dll",
    "$managed\UnityEngine.dll",
    "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.Physics2DModule.dll",
    "$managed\UnityEngine.TextRenderingModule.dll",
    "$managed\UnityEngine.IMGUIModule.dll",
    "$managed\UnityEngine.JSONSerializeModule.dll",
    "$managed\PlayMaker.dll",
    "$game\BepInEx\core\BepInEx.dll",
    "$game\BepInEx\core\0Harmony.dll"
)) {
    if (Test-Path $dll) { Copy-Item -Force $dll $outDir }
}

& $exe $project
exit $LASTEXITCODE
