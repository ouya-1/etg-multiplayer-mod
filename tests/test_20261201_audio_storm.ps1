param([Parameter(Mandatory)][string]$GameDirectory, [switch]$Stress, [string]$Only = '',
    [string]$OutputDirectory = '', [string]$SourceDirectory = '', [switch]$AudioHotPathBaseline)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $project ('build/audio-20261201-' + [guid]::NewGuid().ToString('N')) }
if (Test-Path -LiteralPath $out) { throw "AUDIO_OUTPUT_NOT_FRESH $out" }
New-Item -ItemType Directory -Path $out | Out-Null
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
$hook = Join-Path $out 'ProductHook.cs'
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Out $hook -Members @{ 'EtgMultiplayerMod.cs' = @('EnemyEnableHook') }
$hookText = [IO.File]::ReadAllText($hook)
[IO.File]::WriteAllText($hook, $hookText.Replace('inst.ObserveOldKingActor(__instance);', 'inst.OnOldKingEnemyEnabled(__instance);'))
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerProtocol.cs')))
$revision = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Parent.Identifier.ValueText -eq 'WireProtocol' -and
    $_.Declaration.Variables.Identifier.ValueText -contains 'Revision'
})
if ($revision.Count -ne 1) { throw 'Expected one WireProtocol.Revision' }
$protocol = Join-Path $out 'AudioFixtureProtocol.cs'
[IO.File]::WriteAllText($protocol, "namespace EtgMultiplayer { internal static class AudioFixtureProtocol {`n" + $revision[0].ToFullString() + "`n} }")
$sources = @($hook, $protocol, (Join-Path $PSScriptRoot 'test_20261201_audio_storm.cs'))
$sources += @('AuthoredAudioCapture', 'AuthoredAudioEmitterLease', 'AuthoredAudioJournal',
    'AuthoredAudioDelivery', 'AuthoredAudioTransport', 'AuthoredAudioPlayback',
    'DragunThunderAudio', 'EnemyScriptAudio', 'RoomFootprintWire', 'ProjectileWire') | ForEach-Object { Join-Path $source "EtgMultiplayer$_.cs" }
$sources += @('Capture', 'Emitter', 'Quarantine', 'Listener', 'Order', 'Journal', 'Transport',
    'Playback', 'Lifecycle', 'Recovery', 'Residual', 'RelayEnd', 'ColdCapture', 'Child') |
    ForEach-Object { Join-Path $PSScriptRoot "AuthoredAudio$($_)Tests.cs" }
$sources += Join-Path $PSScriptRoot 'AuthoredAudioPlaybackNativeFixture.cs'
$sources += Join-Path $PSScriptRoot 'AuthoredAudioHotPath2097Tests.cs'
$core = Join-Path $GameDirectory 'BepInEx/core'
foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll')) {
    Copy-Item -LiteralPath (Join-Path $core $name) -Destination $out
}
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$exe = Join-Path $out 'AudioStorm20261201.exe'
& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -optimize+ `
    '-define:AUTHORED_AUDIO_JOURNAL;AUTHORED_AUDIO_TRANSPORT;AUTHORED_AUDIO_PLAYBACK;AUTHORED_AUDIO_CHILD' `
    -main:AudioStorm20261201 "-out:$exe" "-r:$(Join-Path $core '0Harmony.dll')" `
    "-r:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')" $sources 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "AUDIO_COMPILE_FAILED output=$out" }
$runArgs = @()
if ($Only) { $runArgs += "-only:$Only" }
if ($AudioHotPathBaseline) { $runArgs += '-audio-hot-path-baseline' }
& $exe @runArgs 2>&1 | Tee-Object -FilePath (Join-Path $out 'run.log') |
    Where-Object { "$_" -match '^(FAIL |SUMMARY |AUDIO_|PASS audio-(20261201|review2074|review2075|review2076))' }
$testExit = $LASTEXITCODE
Write-Output "AUDIO_OUTPUT $out"
if ($testExit -ne 0) { throw "AUDIO_TEST_FAILED exit=$testExit" }
if ($Stress) {
    $managed = Join-Path $GameDirectory 'EtG_Data/Managed'
    $modDll = Join-Path $project 'build/EtgMultiplayerMod.dll'
    $stressExe = Join-Path $out 'Playtest20261130StressTests.exe'
    $runtime = @($modDll,
        "$managed/Assembly-CSharp.dll", "$managed/Assembly-CSharp-firstpass.dll",
        "$managed/UnityEngine.dll", "$managed/UnityEngine.CoreModule.dll",
        "$managed/UnityEngine.Physics2DModule.dll", "$managed/UnityEngine.TextRenderingModule.dll",
        "$managed/UnityEngine.IMGUIModule.dll", "$managed/UnityEngine.JSONSerializeModule.dll",
        "$managed/PlayMaker.dll", "$core/BepInEx.dll", "$core/0Harmony.dll")
    $references = $runtime | ForEach-Object { "-r:$_" }
    & $compiler -nologo -utf8output -target:exe "-out:$stressExe" `
        (Join-Path $PSScriptRoot 'Playtest20261130StressTests.cs') $references 2>&1 |
        Tee-Object -FilePath (Join-Path $out 'stress-compile.log')
    if ($LASTEXITCODE -ne 0) { throw 'STRESS_COMPILE_FAILED' }
    foreach ($path in $runtime) { Copy-Item -LiteralPath $path -Destination $out -Force }
    & $stressExe $project 2>&1 | Tee-Object -FilePath (Join-Path $out 'stress-run.log')
    if ($LASTEXITCODE -ne 0) { throw 'STRESS_TEST_FAILED' }
}
