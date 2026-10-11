param([switch]$RequireRecoveryIntegration)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$out = Join-Path $project ('local/floor-readiness-native-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $out) { throw "Refusing to overwrite evidence: $out" }
$sourceOut = Join-Path $out 'src'
$null = New-Item -ItemType Directory -Path $sourceOut
$sourceManifest = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -File -Filter '*.cs' | Sort-Object Name | ForEach-Object {
    $copy = Join-Path $sourceOut $_.Name
    Copy-Item -LiteralPath $_.FullName -Destination $copy
    [ordered]@{source=$_.FullName;snapshot=$copy;sha256=(Get-FileHash -LiteralPath $copy).Hash}
})
$managed = Join-Path $game 'EtG_Data/Managed'
$references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll',
    'PlayMaker.dll','UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.ImageConversionModule.dll',
    'UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.IMGUIModule.dll',
    'UnityEngine.ParticleSystemModule.dll','UnityEngine.TextRenderingModule.dll','UnityEngine.JSONSerializeModule.dll') |
    ForEach-Object { Join-Path $managed $_ }
$references += @((Join-Path $game 'BepInEx/core/BepInEx.dll'), (Join-Path $game 'BepInEx/core/0Harmony.dll'))
$cecil = Join-Path $game 'BepInEx/core/Mono.Cecil.dll'
$installed = Join-Path $game 'BepInEx/plugins/EtgMultiplayerMod.dll'
$protected = @($references) + @($cecil)
if (Test-Path -LiteralPath $installed) { $protected += $installed }
$referenceManifest = @($protected | Sort-Object -Unique | ForEach-Object {
    [ordered]@{path=$_;sha256=(Get-FileHash -LiteralPath $_).Hash;length=(Get-Item -LiteralPath $_).Length}
})
$test = Join-Path $PSScriptRoot 'FloorReadinessNativeIlRegression.cs'
Copy-Item -LiteralPath $test -Destination $out
Copy-Item -LiteralPath $PSCommandPath -Destination $out
$sourceManifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'sources.json') -Encoding utf8NoBOM
$referenceManifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'references.json') -Encoding utf8NoBOM
$protocolSource = [IO.File]::ReadAllText((Join-Path $sourceOut 'EtgMultiplayerProtocol.cs'))
$revision = [int][regex]::Match($protocolSource,'public const byte Revision = (\d+);').Groups[1].Value
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$product = Join-Path $out 'EtgMultiplayerMod.FloorReadiness.dll'
$response = Join-Path $out 'real-api-compile.rsp'
$compileArgs = @('-nologo','-utf8output','-codepage:65001','-nostdlib+',
    '-target:library','-langversion:5','-optimize+',"-out:$product") + @($sourceManifest | ForEach-Object snapshot) +
    @($references | ForEach-Object { '-r:' + $_ })
[IO.File]::WriteAllLines($response, @($compileArgs | ForEach-Object { '"' + $_ + '"' }), [Text.UTF8Encoding]::new($true))
$compileOutput = @(& $csc -noconfig ('@' + $response) 2>&1)
$compileExit = $LASTEXITCODE
$compileOutput | Set-Content -LiteralPath (Join-Path $out 'real-api-compile.log') -Encoding utf8NoBOM
$ilCompileExit = $null
$ilExit = $null
$ilOutput = @()
$ilArgs = @()
if ($compileExit -eq 0) {
    Copy-Item -LiteralPath $cecil -Destination $out
    $exe = Join-Path $out 'FloorReadinessNativeIlRegression.exe'
    $ilArgs = @('-nologo','-utf8output','-langversion:5',('-r:' + $cecil),('-out:' + $exe),
        (Join-Path $out 'FloorReadinessNativeIlRegression.cs'),(Join-Path $sourceOut 'BossRushRoutes.cs'))
    $ilCompile = @(& $csc @ilArgs 2>&1)
    $ilCompileExit = $LASTEXITCODE
    $ilCompile | Set-Content -LiteralPath (Join-Path $out 'il-compile.log') -Encoding utf8NoBOM
    if ($ilCompileExit -eq 0) {
        $extra = if ($RequireRecoveryIntegration) { 'require-recovery' } else { 'report-recovery' }
        $ilOutput = @(& $exe (Join-Path $managed 'Assembly-CSharp.dll') $product "$revision" $extra 2>&1)
        $ilExit = $LASTEXITCODE
        $ilOutput | Set-Content -LiteralPath (Join-Path $out 'il-test.log') -Encoding utf8NoBOM
    }
}
$protection = @($referenceManifest | ForEach-Object {
    [ordered]@{path=$_.path;before=$_.sha256;after=(Get-FileHash -LiteralPath $_.path).Hash}
})
$changedProtected = @($protection | Where-Object { $_.before -ne $_.after })
$sourceDrift = @($sourceManifest | Where-Object { (Get-FileHash -LiteralPath $_.source).Hash -ne $_.sha256 } | ForEach-Object source)
$passed = $compileExit -eq 0 -and $ilCompileExit -eq 0 -and $ilExit -eq 0 -and $changedProtected.Count -eq 0
[ordered]@{
    passed=$passed;out=$out;protocol=$revision;compileExit=$compileExit;ilCompileExit=$ilCompileExit;ilExit=$ilExit;
    nativeUnityExecution=$false;harmonyExecution=$false;metadataOnly=$true;deployed=$false;
    requireRecoveryIntegration=$RequireRecoveryIntegration.IsPresent;sourceCount=$sourceManifest.Count;
    sourceDriftDuringRun=$sourceDrift;protection=$protection;command=@($csc,'-noconfig',('@'+$response));
    ilCompileCommand=(@($csc)+$ilArgs);compileOutput=$compileOutput;ilOutput=$ilOutput;
    productSha256=$(if (Test-Path -LiteralPath $product) { (Get-FileHash -LiteralPath $product).Hash } else { $null });
    fixtureSha256=(Get-FileHash -LiteralPath (Join-Path $out 'FloorReadinessNativeIlRegression.cs')).Hash;
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $out 'test_floor_readiness_native.ps1')).Hash
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
$compileOutput | Where-Object { $_ -match ': error ' } | Write-Output
$ilOutput | Write-Output
Write-Output "FLOOR-READINESS-NATIVE out=$out compileExit=$compileExit ilCompileExit=$ilCompileExit ilExit=$ilExit protectedChanges=$($changedProtected.Count)"
if (-not $passed) { throw 'Floor real-API/metadata verification failed; raw evidence retained.' }
