#requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$srcDir = Join-Path $project 'src'
$rulesPath = Join-Path $srcDir 'EtgMultiplayerMinimapDockHoverRules.cs'
$tooltipPath = Join-Path $srcDir 'EtgMultiplayerMinimapDockTooltip.cs'
$dockDropPath = Join-Path $srcDir 'EtgMultiplayerMinimapDockDrop.cs'
$modPath = Join-Path $srcDir 'EtgMultiplayerMod.cs'
$fixturePath = Join-Path $PSScriptRoot 'MinimapDockHoverTests.cs'

$tooltipText = [IO.File]::ReadAllText($tooltipPath)
$dockDropText = [IO.File]::ReadAllText($dockDropPath)
$modText = [IO.File]::ReadAllText($modPath)

# Wiring contracts
if ($dockDropText -notmatch 'MinimapUpdateDockHoverPostfix') { throw 'MISSING_HOVER_POSTFIX_PATCH' }
if ($dockDropText -notmatch 'ClearMinimapDockHoverState\(\)') { throw 'MISSING_HOVER_CLEAR_ON_DEACTIVATE_OR_DROP' }
if ($dockDropText -notmatch 'secondaryDockItems') { throw 'MISSING_SECONDARY_DOCK_FIELD' }
if ($modText -notmatch 'DrawMinimapDockTooltip\(\)') { throw 'MISSING_ONGUI_TOOLTIP_DRAW' }
if ($modText -notmatch 'ClearMinimapDockTooltipCache\(\)') { throw 'MISSING_ONDESTROY_TOOLTIP_CLEANUP' }

# Non-interference contracts: tooltip must be Repaint-only and non-interactive
if ($tooltipText -notmatch 'EventType\.Repaint') { throw 'MISSING_REPAINT_ONLY_GUARD' }
if ($tooltipText -notmatch 'GUI\.BeginGroup') { throw 'MISSING_NON_INTERACTIVE_GROUP_CLIP' }
if ($tooltipText -match 'GUI\.BeginScrollView|GUI\.Button|GUI\.Window') { throw 'INTERACTIVE_IMGUI_NOT_ALLOWED_IN_TOOLTIP' }
if ($tooltipText -notmatch 'minimapDockDragging && minimapDockDragMoved') { throw 'MISSING_DRAG_SUPPRESSION' }
if ($tooltipText -notmatch 'MinimapDockHoverRules\.ShouldTrackDockHover') { throw 'MISSING_HOVER_RULE_GATE' }
if ($tooltipText -notmatch 'bool __runOriginal') { throw 'MISSING_RUN_ORIGINAL_GUARD' }
if ($dockDropText -notmatch 'SuppressMinimapDockHoverThisFrame\(\)') { throw 'MISSING_DRAG_RELEASE_HOVER_SUPPRESSION' }
if ($tooltipText -notmatch 'GUI\.matrix = Matrix4x4\.identity') { throw 'MISSING_GUI_MATRIX_ISOLATION' }
Write-Output 'PASS source-wiring-contracts'

$tempOut = Join-Path ([IO.Path]::GetTempPath()) ('etgm-maphover-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempOut
try {
    $exePath = Join-Path $tempOut 'MinimapDockHoverTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exePath" /reference:System.dll $rulesPath $fixturePath 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Output $_ }
        throw 'MINIMAP_HOVER_TEST_COMPILE_FAILED'
    }
    $run = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $run) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($run -contains 'SUMMARY PASS')) {
        throw 'MINIMAP_HOVER_TESTS_FAILED'
    }
} finally {
    if (Test-Path -LiteralPath $tempOut) { Remove-Item -LiteralPath $tempOut -Recurse -Force }
}
