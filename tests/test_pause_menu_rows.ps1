$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
# Rows the mod adds to native dfGUI menus must not inherit an animation-time world scale (2026-10-29, #365
# pause capture u365-d): the native pause panel opens with HandleShwoop (panel localScale 0.01 -> 1), and
# dfControl.AddControl parents with `transform.parent =`, which keeps the world scale, so a row built during the
# animation keeps localScale = 1/animation scale forever (measured 5810x1788 px, a gray block of one glyph stroke).
# Source wiring only; the rendered size is checked by the native UiCapture pause photo (ui-pause.png + UINET-PAUSE-ROW).
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/pause-menu-rows-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$diag = [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerDiagnosticLog.cs'))
$keys = [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerKeyOptions.cs'))
$checks = 0
$build = $diag.IndexOf('private void TryBuildDiagnosticLogRow(PauseMenuController menu)')
if ($build -lt 0) { throw 'TryBuildDiagnosticLogRow not found' }
$add = $diag.IndexOf('dfButton row = panel.AddControl<dfButton>();', $build)
$reset = $diag.IndexOf('row.transform.localScale = source.transform.localScale;', $build)
$layout = $diag.IndexOf('RelayoutDiagnosticLogRow(menu)', $build)
if ($add -lt 0 -or $reset -lt 0 -or $layout -lt 0) { throw 'Diagnostic row creation, scale reset or relayout missing' }
$checks++
if (-not ($add -lt $reset -and $reset -lt $layout)) { throw 'Diagnostic row scale must be reset right after AddControl and before layout' }
$checks++
$between = $diag.Substring($add, $reset - $add)
if (([regex]::Matches($between, ';')).Count -gt 1) { throw 'Diagnostic row scale reset is not the statement right after AddControl' }
$checks++
if (-not $keys.Contains('control.transform.localScale = prefab.transform.localScale;')) {
    throw 'Key option rows no longer copy the native prefab local scale'
}
$checks++
[ordered]@{ passed = $true; nativeUnityExecution = $false; wiringChecks = $checks } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "PAUSE-MENU-ROWS PASS checks=$checks $out (source wiring; rendered size needs the native pause photo)"
