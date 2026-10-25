$ErrorActionPreference = 'Stop'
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
$rejected = $false
try { Select-ProbeWindowGrid -Displays @($portrait,$side) -RoleCount 2 | Out-Null }
catch { $rejected = $_.Exception.Message -like 'Selected test displays cannot fit*' }
Check $rejected 'default multi-screen path also refuses a host with no primary instead of silently targeting a secondary'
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
    # #95: multi-screen default must pick the display Windows flags primary, not the attached
    # vertical secondary (DISPLAY2 at a negative origin). A one-element candidate list is exactly
    # the case that used to throw PropertyNotFoundException on .Count under StrictMode 2.0.
    $expectedColumns = [Math]::Min($count, 2)
    $expectedRows = [int][Math]::Ceiling($count / [double]$expectedColumns)
    $grid = Select-ProbeWindowGrid -Displays @($primary,$portrait) -RoleCount $count
    Check ($grid.device -eq 'primary' -and $grid.primary -and $grid.columns -eq $expectedColumns -and $grid.rows -eq $expectedRows) 'multi-screen default selects the primary display'
    foreach ($index in 0..($count-1)) {
        $cell = Get-ProbeWindowCell -Index $index -Grid $grid
        $expectedX = ($index % $expectedColumns) * 976
        $expectedY = 40 + [int][Math]::Floor($index / $expectedColumns) * 579
        Check ($cell.x -eq $expectedX -and $cell.y -eq $expectedY) 'primary cell grid'
        Check ($cell.x -ge 0 -and $cell.y -ge 40 -and $cell.x + $grid.cellWidth -le 2560 -and $cell.y + $grid.cellHeight -le 1440) 'cell inside primary work area'
    }
}
Write-Output 'NEGATIVE multi-without-primary-switch -> device=primary (DISPLAY2 portrait ignored, no StrictMode error)'
$layoutSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ProbeWindowLayout.ps1') -Raw
Check ($layoutSource -match '\$candidates = @\(') 'candidate list is array-wrapped at the source (StrictMode single-element safety)'
$grid = Select-ProbeWindowGrid -Displays @($primary) -RoleCount 4
Check ($grid.primary -and $grid.columns -eq 2 -and $grid.rows -eq 2 -and $grid.originY -eq 40) 'primary-only work area'
$cell = Get-ProbeWindowCell -Index 3 -Grid $grid
Check ($cell.x -eq 976 -and $cell.y -eq 619) 'last primary cell'
$above = Display 'above' $false 400 -1440 2560 1400 24 58
$grid = Select-ProbeWindowGrid -Displays @($above) -RoleCount 4
Check ($grid.originY -eq -1440 -and $grid.cellWidth -eq 984 -and $grid.cellHeight -eq 598) 'monitor-specific frame budget'
$tiny = Display 'tiny' $false -800 0 800 600
$grid = Select-ProbeWindowGrid -Displays @($primary,$tiny) -RoleCount 2
Check ($grid.device -eq 'primary' -and $grid.columns -eq 2) 'undersized secondary is ignored instead of silently targeted'
$rejected = $false
try { Get-ProbeWindowCell -Index 4 -Grid $grid | Out-Null } catch { $rejected = $true }
Check $rejected 'index outside role count rejected'
$errors = $null
$tokens = $null
$null = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),[ref]$tokens,[ref]$errors)
Check ($errors.Count -eq 0) 'launcher parses'
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../src/EtgMultiplayerMod.cs') -Raw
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
