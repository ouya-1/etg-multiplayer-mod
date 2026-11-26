#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [string]$SourceRevision)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
function ProductSource([string]$file) {
    if (!$SourceRevision) { return [IO.File]::ReadAllText((Join-Path $SourceRoot "src/$file")) }
    $lines = git -C $SourceRoot show "${SourceRevision}:src/$file"
    if ($LASTEXITCODE -ne 0) { throw "Missing $file at $SourceRevision" }
    $lines -join "`n"
}
$panel = ProductSource 'EtgMultiplayerDropInfoPanel.cs'
function Member([string]$name) {
    $m = [regex]::Match($panel, "(?ms)^        private (?:static )?\w+ $name\(.*?^        \}")
    if (!$m.Success) { throw "Missing panel method: $name" }
    $m.Value
}
function Slice([string]$source, [string]$from, [string]$until, [switch]$Through) {
    $a = $source.IndexOf($from, [StringComparison]::Ordinal)
    $b = if ($a -ge 0) { $source.IndexOf($until, $a + $from.Length, [StringComparison]::Ordinal) } else { -1 }
    if ($b -lt 0) { throw "Missing panel slice: $from .. $until" }
    if ($Through) { $b += $until.Length }
    $source.Substring($a, $b - $a)
}
$draw = Member DrawDropInfoPanel
$members = @(
    (Slice $panel 'private const float DropInfoPanelMaxWidth' 'private void DrawDropInfoPanel(')
    foreach ($name in 'SyncDropInfoRow','ComputeDropInfoSignature','BuildDropInfoVisualLayout','PopulateStatRows',
        'DropInfoLineHeight','DropInfoTextHeight','MeasureDropInfoWidth','DrawDropInfoDescription') { Member $name }
    # A thin recording wrapper calls this unchanged body once per real lookup, hit or miss.
    (Member DropInfoLayoutDetails).Replace('private void DropInfoLayoutDetails(', 'private void ProductLayoutDetails(')
    (Slice (Member EnsureDropInfoStyles) 'private void EnsureDropInfoStyles(' 'dropInfoTitleStyle = new GUIStyle(')
    'dropInfoTitleStyle = dropInfoSectionStyle = dropInfoSubStyle = dropInfoHintStyle = new GUIStyle(scale); }'
    'void PanelFrame(float width, float scale, string share = "", float availableHeight = 300f) {'
    (Slice $draw 'EnsureDropInfoStyles(scale);' 'if (dropInfoRow == null)')
    # Supply only the surrounding HUD/IMGUI measurements; skip header paint, not the viewport decision.
    'float available=availableHeight*scale, headerBandHeight=50*scale, scrollCueHeight=18*scale, hintHeight=16*scale;'
    'float pad=DropInfoPanelPad*scale, unit=Math.Max(1f,(float)Math.Round(scale)), x=0, top=0; bool showCycleHint=false;'
    'dropInfoShareStyle=dropInfoSubStyle; drawnShare=drawnLabel=new Rect();'
    (Slice $draw 'string shareHint =' 'UiTheme.Panel(panel,').Replace('dropInfoRow.pickup != null','share.Length != 0').Replace('DropInfoShareHintText(dropInfoRow.pickup)','share')
    (Slice $draw 'float viewportTop =' 'DrawDropInfoDescription(viewport, scale);' -Through)
    (Slice $draw '// 实时 F 共享浮框' 'UiTheme.Panel(shareBox,')
    'drawnShare = shareBox;'
    (Slice $draw 'UiSkin.ShadowLabel(new Rect(shareBox.x' '), shareHint, dropInfoShareStyle);' -Through).Replace('UiSkin.ShadowLabel(', 'RecordShareLabel(')
    '}'
    '}'
)
$run = New-OfflineFixture '' 'etgm-dropinfo-cache-'
try {
    $slice = Join-Path $run.Scratch 'Panel.cs'
    [IO.File]::WriteAllText($slice, 'using System; using System.Collections.Generic; namespace EtgMultiplayer { partial class CacheTest {' + ($members -join "`n") + '} }')
    $model = Join-Path $run.Scratch 'Layout.cs'
    [IO.File]::WriteAllText($model, (ProductSource 'EtgMultiplayerDropInfoLayout.cs'))
    $exe = Join-Path $run.Scratch 'CacheTest.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $build = Invoke-OfflineFixtureProcess $run $compiler @('-nologo','-codepage:65001','-utf8output','-langversion:5',"-out:$exe",
        $slice, $model, (Join-Path $PSScriptRoot 'DropInfoLayoutCacheTests.cs')) 'compile'
    if ($build.ExitCode -ne 0) { throw $build.Text }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode -ne 0) { throw 'DROP_INFO_LAYOUT_CACHE_FAILED' }
} finally { Remove-OfflineFixtureScratch $run }
