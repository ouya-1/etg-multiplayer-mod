#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory, [string]$SourcePath = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE' }
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $out
if (-not $SourcePath) { $SourcePath = Join-Path $root 'src/EtgMultiplayerEnemyStatus.cs' }
$text = [IO.File]::ReadAllText($SourcePath)
$members = @()
$owned = [regex]::Match($text, '(?ms)^    internal sealed class OwnedPresentationMaterial\b.*?^    \}').Value
$scoped = [regex]::Match($text, '(?ms)^    internal sealed class ScopedPresentationTint\b.*?^    \}').Value
$methods = @('ReadEnemyStatus', 'ReceiveEnemyFlashSequence', 'TickEnemyFlash', 'RestoreEnemyFlash', 'AddEnemyFlashSprite', 'ResetEnemyStatusState')
if ($scoped) { $methods += 'AddEnemyFlashSurface' }
foreach ($name in $methods) {
    $match = [regex]::Matches($text, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($match.Count -eq 0 -and $name -in @('RestoreEnemyFlash', 'AddEnemyFlashSprite')) { continue }
    if ($match.Count -ne 1) { throw "STATUS_METHOD_NOT_UNIQUE: $name" }
    $members += $match[0].Value
}
$state = [regex]::Matches($text, '(?ms)^        private sealed class EnemyFlashState\b.*?^        \}')
if ($state.Count -ne 1) { throw 'FLASH_STATE_NOT_UNIQUE' }
$members += $state[0].Value
if ($scoped) {
    $surface = [regex]::Matches($text, '(?ms)^        private struct EnemyFlashSurface\b.*?^        \}')
    if ($surface.Count -ne 1) { throw 'FLASH_SURFACE_NOT_UNIQUE' }
    $members += $surface[0].Value
}
foreach ($field in 'localPredictedFlashAt','LocalPredictedFlashSkipSeconds') {
    $members += [regex]::Match($text,"(?m)^        private [^;\r\n]+\b$field\b[^;]*;").Value
}
foreach ($name in @('EnemyFlashSeconds', 'StatusCharmBit', 'StatusOtherTintBit', 'StatusStunVfxBit', 'StatusGreenFireBit', 'StatusIdentifiers', 'OverrideColorSourcesField', 'ExtantStunVfxField', 'IndependentDamageFlashersField', 'StatusWolfDebuffBit', 'WolfStatusEffectsField', 'WolfStatusDataField')) {
    $match = [regex]::Matches($text, '(?ms)^        private static readonly [^\r\n]*\b' + $name + '\b[^;]*;|^        private const [^\r\n]*\b' + $name + '\b[^;]*;')
    if ($match.Count -eq 0 -and $name -in @('IndependentDamageFlashersField', 'StatusWolfDebuffBit', 'WolfStatusEffectsField', 'WolfStatusDataField', 'OverrideColorSourcesField', 'ExtantStunVfxField')) { continue }
    if ($match.Count -ne 1) { throw "STATUS_DECLARATION_NOT_UNIQUE: $name" }
    $members += $match[0].Value
}
$source = Join-Path $out 'StatusColorMethods.cs'
[IO.File]::WriteAllText($source, 'using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { ' + $owned + $scoped + ' public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }', [Text.UTF8Encoding]::new($false))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'EnemyStatusColorTests.exe'
Write-Output 'BOUNDARY: Active effect lists remain empty; Wolf resource access throws. No Wolf status coverage.'
$define = @()
if ($owned) { $define += '-define:OWNED_PRESENTATION_MATERIAL' }
& $csc -nologo -noconfig -codepage:65001 -langversion:5 @define ("-r:" + (Join-Path (Split-Path -Parent $csc) 'System.dll')) ("-r:" + (Join-Path (Split-Path -Parent $csc) 'System.Core.dll')) "-out:$exe" $source (Join-Path $PSScriptRoot 'EnemyStatusColorTests.cs') (Join-Path $PSScriptRoot 'fixtures/PresentationPropertyBlockStub.cs')
if ($LASTEXITCODE -ne 0) { throw 'STATUS_COLOR_COMPILE_FAILED' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'STATUS_COLOR_TEST_FAILED' }
exit 0
