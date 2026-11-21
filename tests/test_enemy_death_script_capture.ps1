#requires -Version 7
param(
    [string]$Revision = '',
    [Parameter(Mandatory)][string]$NativeSourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($outputRoot) -ne [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $outputRoot) { throw 'OUTPUT_NOT_FRESH' }
function Read-Product([string]$name) {
    if (!$Revision) { return Get-Content -Raw -LiteralPath (Join-Path $project "src/$name") }
    $lines = & git -C $project show "${Revision}:src/$name"
    if ($LASTEXITCODE) { throw "Missing revision source $name" }
    return $lines -join "`n"
}
function Read-Method([string]$text, [string]$name) {
    $match = [regex]::Match($text, '(?ms)^        (?:private|public) [^\r\n(]+ ' + [regex]::Escape($name) + '\(.*?^        \}')
    if (!$match.Success) { throw "Missing method $name" }
    return $match.Value
}
$projectiles = Read-Product 'EtgMultiplayerProjectiles.cs'
$vfx = Read-Product 'EtgMultiplayerEnemyVfx.cs'
$parts = [Collections.Generic.List[string]]::new()
$parts.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($name in @('EnemyBankProjectileCreated', 'MeduziBulletSpawned', 'MeduziBankProjectileIndex', 'ProjectileMatches', 'TryFindEnemyActor')) {
    $parts.Add((Read-Method $projectiles $name))
}
foreach ($name in @('EnemyBulletScriptInitializing', 'EnemyBulletScriptDestroyed')) {
    if ($projectiles.Contains("void $name(")) { $parts.Add((Read-Method $projectiles $name)) }
    else { $parts.Add("public static void $name(BulletScriptSource source) { }") }
}
$parts.Add((Read-Method $vfx 'EnemyVfxDyingIdFor'))
$clear = Read-Method $projectiles 'ClearProjectileState'
$clearStatement = if ($clear.Contains('enemyScriptOwners.Clear();')) { 'enemyScriptOwners.Clear();' } else { '' }
$parts.Add("private void ClearCapturedScriptOwners() { $clearStatement }")
$parts.Add('} }')
[void](New-Item -ItemType Directory -Path $outputRoot)
$source = Join-Path $outputRoot 'ProductMethods.cs'
$executable = Join-Path $outputRoot 'EnemyDeathScriptCapture.exe'
[IO.File]::WriteAllText($source, ($parts -join "`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$nativeBloodbulon = Join-Path (Resolve-Path -LiteralPath $NativeSourceDirectory).Path 'BloodbulonDeathBurst1.cs'
$sources = @($source, (Join-Path $PSScriptRoot 'EnemyDeathScriptCaptureTests.cs'), $nativeBloodbulon)
& $compiler /nologo /utf8output /codepage:65001 /target:exe /langversion:5 "/out:$executable" @sources *> (Join-Path $outputRoot 'compile.log')
if ($LASTEXITCODE) { Get-Content (Join-Path $outputRoot 'compile.log'); throw 'COMPILE_FAILED' }
& $executable | Tee-Object -FilePath (Join-Path $outputRoot 'test.log')
$testExit = $LASTEXITCODE
$result = [ordered]@{ revision = $Revision; exitCode = $testExit; nativeExecution = $false; source = $source }
$result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $outputRoot 'result.json') -Encoding utf8
exit $testExit
