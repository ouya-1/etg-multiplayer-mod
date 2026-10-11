# R87 Mimic beam real-engine API compile check.
#
# This does NOT launch the game and does NOT deploy a DLL. It compiles the WHOLE
# mod source tree against the REAL Enter the Gungeon managed assemblies + BepInEx /
# 0Harmony, using the SAME reference set, compiler switches and response-file
# mechanism as build_and_run.ps1 (the offline product build). That proves every
# Unity / BepInEx / Harmony / ETG API symbol the mimic lane touches actually
# resolves against the shipping binaries -- something the pure stand-in test suites
# (tests/MimicBeam*Tests.cs, which compile with hand-written UnityEngine/HarmonyLib
# stand-ins) structurally cannot show.
#
# The tree is mid-flight: unrelated lanes (NPC PlayMaker, StatueTrail, DragunIntro)
# may not compile at a given moment. Any compiler failure fails this scratch
# check; absence of a diagnostic naming one module is not compilation proof.
# test_mimic_beam.ps1 is the canonical focused real-API harness. Output goes to a
# private path under build/, never to BepInEx/plugins.
param(
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$root = Split-Path -Parent $project
$managed = Join-Path $root 'EtG_Data\Managed'
if (-not $Out) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $Out = Join-Path $project ('build\mimic-beam-realcompile-' + $stamp + '.dll')
}
$own = @('EtgMultiplayerMimicBeam.cs', 'EtgMultiplayerMimicBeamWire.cs')
foreach ($name in $own) {
    $path = Join-Path $project ('src\' + $name)
    if (-not (Test-Path -LiteralPath $path)) { throw ('Owned mimic source missing: ' + $path) }
}
$refs = @(
    "$managed\mscorlib.dll",
    "$managed\System.dll",
    "$managed\System.Core.dll",
    "$root\BepInEx\core\BepInEx.dll",
    "$root\BepInEx\core\0Harmony.dll",
    "$managed\Assembly-CSharp.dll",
    "$managed\Assembly-CSharp-firstpass.dll",
    "$managed\PlayMaker.dll",
    "$managed\UnityEngine.dll",
    "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.ImageConversionModule.dll",
    "$managed\UnityEngine.PhysicsModule.dll",
    "$managed\UnityEngine.Physics2DModule.dll",
    "$managed\UnityEngine.IMGUIModule.dll",
    "$managed\UnityEngine.ParticleSystemModule.dll",
    "$managed\UnityEngine.TextRenderingModule.dll",
    "$managed\UnityEngine.JSONSerializeModule.dll"
) | ForEach-Object { "-r:$_" }
$sources = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -File |
    Sort-Object Name | ForEach-Object { $_.FullName })
# Mirror build_and_run.ps1: the full command line exceeds the Windows limit, so the
# inputs travel through a response file exactly like the product build does.
$response = Join-Path $project ('build\mimic-beam-realcompile.rsp')
$compileArgs = @('-nologo', '-utf8output', '-codepage:65001', '-noconfig', '-nostdlib+',
    '-target:library', '-langversion:5', '-optimize+', "-out:$Out") + $sources + $refs
[IO.File]::WriteAllLines($response, @($compileArgs | ForEach-Object { '"' + $_ + '"' }),
    [Text.UTF8Encoding]::new($true))
$output = & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' ("@" + $response) 2>&1
$code = $LASTEXITCODE
$lines = @($output | ForEach-Object { [string]$_ })
$errors = @($lines | Where-Object { $_ -match ': error ' })
$mimicErrors = @($errors | Where-Object { $_ -match 'EtgMultiplayerMimicBeam' })
$foreignErrors = @($errors | Where-Object { $_ -notmatch 'EtgMultiplayerMimicBeam' })
Write-Output ("MIMIC-BEAM-REALCOMPILE exit=" + $code + " out=" + $Out)
$summary = "MIMIC-BEAM-REALCOMPILE totalErrors=" + $errors.Count + " mimicErrors=" + $mimicErrors.Count + " foreignErrors=" + $foreignErrors.Count
Write-Output $summary
foreach ($e in $mimicErrors) { Write-Output ("MIMIC-LANE-ERROR " + $e) }
if ($code -ne 0 -or $errors.Count -gt 0) {
    foreach ($e in $foreignErrors) { Write-Output ("OTHER-COMPILE-ERROR " + $e) }
    Write-Output 'MIMIC-BEAM-REALCOMPILE FAILED: complete compiler success is required.'
    exit 1
}
Write-Output 'MIMIC-BEAM-REALCOMPILE OK: whole product tree compiled against the real assemblies.'
exit 0
