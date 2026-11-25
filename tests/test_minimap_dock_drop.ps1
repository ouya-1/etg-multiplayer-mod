#requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$srcDir = Join-Path $project 'src'
$rulesPath = Join-Path $srcDir 'EtgMultiplayerMinimapDockDragRules.cs'
$overlayRulesPath = Join-Path $srcDir 'EtgMultiplayerOverlayGateRules.cs'
$hookPath = Join-Path $srcDir 'EtgMultiplayerMinimapDockDrop.cs'
$mapTeleportPath = Join-Path $srcDir 'EtgMultiplayerMapTeleport.cs'
$dropInfoPath = Join-Path $srcDir 'EtgMultiplayerDropInfoPanel.cs'
$hudPath = Join-Path $srcDir 'EtgMultiplayerHud.cs'
$modPath = Join-Path $srcDir 'EtgMultiplayerMod.cs'
$fixturePath = Join-Path $PSScriptRoot 'MinimapDockDropTests.cs'

$hookText = [IO.File]::ReadAllText($hookPath)
$mapTeleportText = [IO.File]::ReadAllText($mapTeleportPath)
$dropInfoText = [IO.File]::ReadAllText($dropInfoPath)
$hudText = [IO.File]::ReadAllText($hudPath)
$modText = [IO.File]::ReadAllText($modPath)

if ($hudText -notmatch 'OverlayGateRules\.ShouldSuppressWorldHudOverlay') { throw 'MISSING_HUD_OVERLAY_RULE_CALL' }
if ($modText -notmatch 'IsBlockingOverlayUiOpen\(\)') { throw 'MISSING_ONGUI_OVERLAY_GATE' }

if ($mapTeleportText -notmatch 'InstallMinimapDockDropHooks\(harmony\)') { throw 'MISSING_MINIMAP_HOOK_INSTALL' }
if ($mapTeleportText -notmatch 'ConsumeMinimapDockTeleportSuppression\(\)') { throw 'MISSING_TELEPORT_SUPPRESSION' }
if ($dropInfoText -notmatch 'Minimap\.Instance\.IsFullscreen') { throw 'MISSING_DROPINFO_FULLSCREEN_GATE' }
if ($dropInfoText -notmatch 'personalPauseActive') { throw 'MISSING_DROPINFO_PERSONAL_PAUSE_GATE' }
if ($dropInfoText -notmatch 'AmmonomiconController') { throw 'MISSING_DROPINFO_AMMONOMICON_GATE' }
if ($hookText -notmatch 'minimapDockDragOriginLocal' -or $hookText -notmatch '\.localPosition') { throw 'MISSING_LOCAL_POSITION_RESTORE' }
if ($hookText -notmatch 'items\.Count == 0') { throw 'MISSING_EMPTY_DOCK_GUARD' }
foreach ($methodName in @('HandlePanelVisibility', 'SelectDockItem', 'Update', 'Deactivate', 'DropSelectedItem')) {
    if ($hookText -notmatch ('"' + $methodName + '"')) { throw "MISSING_MINIMAP_PATCH_$methodName" }
}
Write-Output 'PASS source-wiring-contracts'

$tempOut = Join-Path ([IO.Path]::GetTempPath()) ('etgm-mapdrop-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempOut
try {
    $exePath = Join-Path $tempOut 'MinimapDockDropTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exePath" /reference:System.dll $rulesPath $overlayRulesPath $fixturePath 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Output $_ }
        throw 'MINIMAP_DROP_TEST_COMPILE_FAILED'
    }
    $run = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $run) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($run -contains 'SUMMARY PASS')) {
        throw 'MINIMAP_DROP_TESTS_FAILED'
    }
} finally {
    if (Test-Path -LiteralPath $tempOut) { Remove-Item -LiteralPath $tempOut -Recurse -Force }
}
