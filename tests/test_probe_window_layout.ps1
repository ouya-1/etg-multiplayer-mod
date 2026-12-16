$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
. (Join-Path $PSScriptRoot 'ProbeWindowLayout.ps1')
$checks = 0
function Check($condition, $message) {
    if (-not $condition) { throw "FAIL $message" }
    $script:checks++
}
function Display([string]$name, [bool]$primary, [int]$x, [int]$y, [int]$width, [int]$height, [int]$frameW = 16, [int]$frameH = 39) {
    [pscustomobject]@{device=$name;primary=$primary;left=$x;top=$y;width=$width;height=$height;
        frameWidth=$frameW;frameHeight=$frameH;dpi=96}
}
$primary = Display 'primary' $true 0 40 2560 1400
$portrait = Display 'secondary' $false -1440 -448 1440 2560
$chosen = Select-ProbeWindowGrid -Displays @($primary,$portrait) -RoleCount 2 -PrimaryDisplay
Check ($chosen.primary -and $chosen.device -eq 'primary' -and $chosen.originX -eq 0) 'explicit primary overrides attached secondary'
Check ($chosen.displayCount -eq 2 -and $chosen.layout -eq 'multi' -and -not $chosen.sideBySide -and $chosen.clientWidth -eq 960 -and $chosen.cellWidth -eq 976) 'multi-screen path keeps the legacy 960x540 cell logic'
Write-Output ('MULTI-SCREEN displayCount=' + $chosen.displayCount + ' layout=' + $chosen.layout + ' sideBySide=' + $chosen.sideBySide + ' cell=' + $chosen.cellWidth + 'x' + $chosen.cellHeight + ' client=' + $chosen.clientWidth + 'x' + $chosen.clientHeight + ' origin=' + $chosen.originX + ',' + $chosen.originY)
# A sole display is the only possible host: use it explicitly even when Windows did not flag it primary.
# This is the SCREENS=1 path that previously reached the multi-screen .Count probe and crashed.
$single = Select-ProbeWindowGrid -Displays @($primary) -RoleCount 2
Check ($single.displayCount -eq 1 -and $single.screenCount -eq 1 -and $single.layout -eq 'single' -and $single.sideBySide) 'sole display uses explicit single-screen side-by-side branch'
Check ($single.clientWidth -eq 960 -and $single.clientHeight -eq 540 -and $single.cellWidth -eq 976 -and $single.cellHeight -eq 579 -and $single.originX -eq 0 -and $single.originY -eq 40) 'left window is a 960x540 client at x=0'
$right = Get-ProbeWindowCell -Index 1 -Grid $single
Check ($right.x -eq 976 -and ($right.x + $single.cellWidth) -eq 1952) 'right window starts at x=cellWidth and keeps the same 960x540 client'
$side = Display 'side' $false 1440 0 1280 720
$rejected = $false
try { Select-ProbeWindowGrid -Displays @($portrait,$side) -RoleCount 2 -PrimaryDisplay | Out-Null }
catch { $rejected = $_.Exception.Message -like 'Selected test displays cannot fit*' }
Check $rejected 'explicit primary still refuses a multi-display host with no primary'
# Negative 1: null/empty displays must use the measured fallback and the side-by-side branch,
# never $null.Count under StrictMode.
$fallbacks = @()
foreach ($candidate in @($null, @(), @($null))) {
    $fallback = Select-ProbeWindowGrid -Displays $candidate -RoleCount 2
    $fallbacks += $fallback
}
Check ($fallbacks.Count -eq 3 -and @($fallbacks | Where-Object { $_.screenCount -ne 0 -or $_.displaySource -ne 'fallback-2560x1440' -or $_.layout -ne 'single' -or -not $_.sideBySide }).Count -eq 0) 'null/empty displays use StrictMode-safe 2560x1440 fallback'
Write-Output 'NEGATIVE displays=null -> layout=single sideBySide=True screenCount=0 (3/3, no StrictMode error)'
# Negative 2: a screen too narrow for two 960x540-client windows is a named stop, not a crash or a launch.
$narrow = Display 'narrow' $true 0 0 1920 1080
$layoutFailure = ''
try { Select-ProbeWindowGrid -Displays @($narrow) -RoleCount 2 | Out-Null }
catch { $layoutFailure = $_.Exception.Message }
Check ($layoutFailure -like 'Selected test displays cannot fit*') 'undersized single screen stops before launch with the existing runner fit refusal'
Write-Output 'NEGATIVE single-screen-too-narrow -> Selected test displays cannot fit all 960x540 windows including borders'
function Window([string]$role, [int]$x, [int]$y, [int]$width, [int]$height) {
    [pscustomobject]@{role=$role;pid=1;hwnd=100;visible=$true;minimized=$false;
        left=$x;top=$y;right=($x+$width);bottom=($y+$height);width=$width;height=$height;
        clientWidth=960;clientHeight=540;clientIs960x540=$true}
}
$layoutGrid = [pscustomobject]@{screenCount=1;displayCount=1;displaySource='enumerated';layout='single';sideBySide=$true;
    columns=2;cellWidth=982;cellHeight=596;clientWidth=960;clientHeight=540;frameWidth=22;frameHeight=56;
    workLeft=0;workTop=0;workWidth=3840;workHeight=2160}
$okWindows = @((Window 'A' 0 0 982 596), (Window 'B' 982 0 982 596))
$okSummary = Get-ProbeWindowLayoutSummary -Windows $okWindows -ExpectedCount 2 -Grid $layoutGrid
Check ($okSummary.passed -and $okSummary.windowCount -eq 2 -and -not $okSummary.overlap -and $okSummary.allOnScreen -and $okSummary.allVisible) 'two visible non-overlapping on-screen windows pass'
Check ($okSummary.layoutPreflight -eq $true -and $okSummary.productAcceptance -eq $false -and $okSummary.ticketAcceptance -eq $false) 'layout receipt is preflight-only, not product or ticket acceptance'
Check ($okSummary.overlapDerived -eq $true -and $okSummary.allOnScreenDerived -eq $true -and
       $okSummary.overlapFormula -like '*A.left < B.right*' -and
       $okSummary.allOnScreenFormula -like '*left >= workLeft*') 'overlap and on-screen are derived with explicit formulas'
Check ($okSummary.columns -eq 2 -and $okSummary.cellWidth -eq 982 -and $okSummary.cellHeight -eq 596 -and
       $okSummary.clientWidth -eq 960 -and $okSummary.clientHeight -eq 540) 'receipt carries the single-screen grid geometry'
$overlapWindows = @((Window 'A' 0 0 982 596), (Window 'B' 900 0 982 596))
$overlapSummary = Get-ProbeWindowLayoutSummary -Windows $overlapWindows -ExpectedCount 2 -Grid $layoutGrid
Check (-not $overlapSummary.passed -and $overlapSummary.overlap -and $overlapSummary.code -eq 'WINDOW_OUTSIDE_TEST_CELL') 'overlapping windows use the existing runner failure vocabulary'
Write-Output 'NEGATIVE two-window-overlap -> overlap=True code=WINDOW_OUTSIDE_TEST_CELL'
$nullGridSummary = Get-ProbeWindowLayoutSummary -Windows $okWindows -ExpectedCount 2 -Grid $null
Check (-not $nullGridSummary.boundsKnown -and $null -eq $nullGridSummary.screenBounds.left -and
       $null -eq $nullGridSummary.screenBounds.right -and $null -eq $nullGridSummary.allOnScreen -and
       -not $nullGridSummary.allOnScreenDerived -and $nullGridSummary.allOnScreenSource -like 'unavailable:*' -and
       -not $nullGridSummary.passed) 'missing grid leaves bounds null and allOnScreen unknown, never 2560x1440 fake provenance'
Write-Output 'NEGATIVE grid-null -> bounds=null allOnScreen=unknown passed=False'
foreach ($count in 1..4) {
    $grid = Select-ProbeWindowGrid -Displays @($primary,$portrait) -RoleCount $count
    Check ($grid.device -eq 'secondary' -and $grid.columns -eq 1 -and $grid.rows -eq $count) 'portrait secondary selected'
    foreach ($index in 0..($count-1)) {
        $cell = Get-ProbeWindowCell -Index $index -Grid $grid
        Check ($cell.x -eq -1440 -and $cell.y -eq (-448 + $index * 579)) 'negative origin retained'
        Check ($cell.x + $grid.cellWidth -le 0 -and $cell.y + $grid.cellHeight -le 2112) 'cell inside secondary'
    }
}
$layoutSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ProbeWindowLayout.ps1') -Raw
Check ($layoutSource -match '\$candidates = @\(') 'candidate list is array-wrapped at the source (StrictMode single-element safety)'
Check ($layoutSource -match 'Where-Object \{ -not \$_\.primary \}') 'multi-screen default prefers the secondary display (user ruling; primary-default must not return)'
$grid = Select-ProbeWindowGrid -Displays @($primary) -RoleCount 4
Check ($grid.primary -and $grid.columns -eq 2 -and $grid.rows -eq 2 -and $grid.originY -eq 40) 'primary-only work area'
$cell = Get-ProbeWindowCell -Index 3 -Grid $grid
Check ($cell.x -eq 976 -and $cell.y -eq 619) 'last primary cell'
$above = Display 'above' $false 400 -1440 2560 1400 24 58
$grid = Select-ProbeWindowGrid -Displays @($primary,$above) -RoleCount 4
Check ($grid.originY -eq -1440 -and $grid.cellWidth -eq 984 -and $grid.cellHeight -eq 598) 'monitor-specific frame budget'
$tiny = Display 'tiny' $false -800 0 800 600
$rejected = $false
try { Select-ProbeWindowGrid -Displays @($primary,$tiny) -RoleCount 2 | Out-Null }
catch { $rejected = $_.Exception.Message -like 'Selected test displays cannot fit*' }
Check $rejected 'undersized secondary does not silently use primary'
$rejected = $false
try { Get-ProbeWindowCell -Index 4 -Grid $grid | Out-Null } catch { $rejected = $true }
Check $rejected 'index outside role count rejected'
# #365: one large (1920x1080) window beside one 960x540 window on the measured single screen.
$host4k = Display 'host4k' $true 0 0 3840 2160 22 56
foreach ($largeIndex in 0..1) {
    $pair = Set-ProbeWindowGridLargeCell -Grid (Select-ProbeWindowGrid -Displays @($host4k) -RoleCount 2) -Index $largeIndex
    $cells = @((Get-ProbeWindowCell -Index 0 -Grid $pair), (Get-ProbeWindowCell -Index 1 -Grid $pair))
    $big = $cells[$largeIndex]
    $small = $cells[1 - $largeIndex]
    Check ($big.clientWidth -eq 1920 -and $big.clientHeight -eq 1080 -and $big.width -eq 1942 -and $big.height -eq 1136) 'large cell is a 1920x1080 client plus the measured frame'
    Check ($small.clientWidth -eq 960 -and $small.clientHeight -eq 540 -and $small.width -eq 982 -and $small.height -eq 596) 'the other cell keeps the 960x540 contract'
    Check ($cells[0].x -eq 0 -and $cells[1].x -eq $cells[0].width -and $cells[0].y -eq 0 -and $cells[1].y -eq 0) 'cells stay left to right without a gap or overlap'
    $pairWindows = @(foreach ($i in 0..1) {
        [pscustomobject]@{role=@('A','B')[$i];pid=1;hwnd=(100 + $i);visible=$true;minimized=$false;
            left=$cells[$i].x;top=$cells[$i].y;right=($cells[$i].x + $cells[$i].width);bottom=($cells[$i].y + $cells[$i].height);
            width=$cells[$i].width;height=$cells[$i].height;clientWidth=$cells[$i].clientWidth;clientHeight=$cells[$i].clientHeight}
    })
    $pairSummary = Get-ProbeWindowLayoutSummary -Windows $pairWindows -ExpectedCount 2 -Grid $pair
    Check ($pairSummary.passed -and -not $pairSummary.overlap -and $pairSummary.allOnScreen) 'large pair passes the measured no-overlap on-screen summary'
}
$legacyPair = Select-ProbeWindowGrid -Displays @($host4k) -RoleCount 2
$legacyCell = Get-ProbeWindowCell -Index 1 -Grid $legacyPair
Check ($legacyCell.x -eq 982 -and $legacyCell.width -eq 982 -and $legacyCell.height -eq 596 -and
       $legacyCell.clientWidth -eq 960 -and $legacyCell.clientHeight -eq 540) 'without a large cell the pair geometry is unchanged'
$layoutFailure = ''
try { Set-ProbeWindowGridLargeCell -Grid (Select-ProbeWindowGrid -Displays @($primary) -RoleCount 2) -Index 0 | Out-Null }
catch { $layoutFailure = $_.Exception.Message }
Check ($layoutFailure -like 'Selected test display cannot fit a 1920x1080 window*') 'a screen too small for the large pair stops before launch'
$layoutFailure = ''
try { Set-ProbeWindowGridLargeCell -Grid (Select-ProbeWindowGrid -Displays @($primary) -RoleCount 4) -Index 0 | Out-Null }
catch { $layoutFailure = $_.Exception.Message }
Check ($layoutFailure -like 'A large test window needs*') 'the large cell is only for the two-role side-by-side pair'
# The runtime cell check and the launch size must read the per-index cell, not the grid-wide 960x540.
Check ($layoutSource -match '\$outer\.Right -le \(\$x \+ \$cell\.width\)' -and
       $layoutSource -match '\$client\.Right -eq \$cell\.clientWidth -and \$client\.Bottom -eq \$cell\.clientHeight') 'window evidence fits the per-index cell'
$launcherSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check ($launcherSource -match '''-screen-width'',\$cell\.clientWidth\.ToString\(\),''-screen-height'',\$cell\.clientHeight\.ToString\(\)' -and
       $launcherSource -match '''-etgm-window'',\("\{0\}x\{1\}" -f \$cell\.clientWidth,\$cell\.clientHeight\)') 'launcher sizes each window from its own cell'
Write-Output 'LARGE-PAIR 1920x1080 + 960x540 on 3840x2160: both orders pass; 2560x1400 and 4-role grids refused'
$errors = $null
$tokens = $null
$null = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),[ref]$tokens,[ref]$errors)
Check ($errors.Count -eq 0) 'launcher parses'
$source = Get-Content -LiteralPath (Resolve-EtgmSrc (Split-Path $PSScriptRoot) 'EtgMultiplayerMod.cs') -Raw
$start = $source.IndexOf('else if (string.Compare(a, "-etgm-pos", true)')
$end = $source.IndexOf('else if (string.Compare(a, "-etgm-steam-backend", true)', $start)
Check ($start -ge 0 -and $end -gt $start) 'product position parser found'
$branch = $source.Substring($start,$end-$start).Trim().Substring(5)
$gate = [regex]::Match($source, 'if \(([^;\r\n]+) && \(Time.frameCount & 15\) == 0\)').Groups[1].Value
Check ($gate.Length -gt 0) 'product placement gate found'
Add-Type -TypeDefinition @"
public class ProbePositionFixture {
    public bool wantWindowPosition;
    public int winX=-1, winY=-1;
    public bool Place { get { return $gate; } }
    public void Parse(string[] args) {
        for(int i=0;i<args.Length;i++) { string a=args[i]; $branch }
    }
}
"@
foreach ($position in @('-2160,-672','0,0','-1,-1','120,-600')) {
    $fixture = [ProbePositionFixture]::new()
    $fixture.Parse(@('-etgm-pos',$position))
    Check ($fixture.Place -and "$($fixture.winX),$($fixture.winY)" -eq $position) 'explicit signed position accepted'
}
foreach ($arguments in @(@(),@('-etgm-pos'),@('-etgm-pos','bad'),@('-etgm-pos','1,bad'))) {
    $fixture = [ProbePositionFixture]::new()
    $fixture.Parse([string[]]$arguments)
    Check (-not $fixture.Place) 'missing or invalid position does not move window'
}
$actual = Get-ProbeWindowGrid -RoleCount 2
Check ($actual.roleCount -eq 2 -and $actual.clientWidth -eq 960 -and $actual.clientHeight -eq 540) 'actual monitor read-only layout keeps the 960x540 client contract'
Check ($actual.displayCount -ge 1 -and $actual.layout -in @('single','multi')) 'actual layout records displayCount and layout'
if ($actual.sideBySide) {
    Check ($actual.displayCount -eq 1 -and $actual.screenCount -eq 1 -and $actual.originX -eq 0 -and $actual.originY -eq 0) 'actual single screen starts both windows at the work-area origin'
    Check ($actual.cellWidth -eq (960 + $actual.frameWidth) -and $actual.cellHeight -eq (540 + $actual.frameHeight)) 'actual outer cells are client plus the measured frame'
}
Write-Output ('ACTUAL SCREENS=' + $actual.screenCount + ' displayCount=' + $actual.displayCount + ' layout=' + $actual.layout + ' device=' + $actual.device + ' cell=' + $actual.cellWidth + 'x' + $actual.cellHeight + ' client=' + $actual.clientWidth + 'x' + $actual.clientHeight)
"PASS window-layout checks=$checks; no windows launched or moved"
$actual | ConvertTo-Json
