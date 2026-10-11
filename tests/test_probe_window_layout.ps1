$ErrorActionPreference = 'Stop'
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
$rejected = $false
try { Select-ProbeWindowGrid -Displays @($portrait) -RoleCount 2 -PrimaryDisplay | Out-Null }
catch { $rejected = $_.Exception.Message -like 'Selected test displays cannot fit*' }
Check $rejected 'explicit primary cannot silently fall back to secondary'
foreach ($count in 1..4) {
    $grid = Select-ProbeWindowGrid -Displays @($primary,$portrait) -RoleCount $count
    Check ($grid.device -eq 'secondary' -and $grid.columns -eq 1 -and $grid.rows -eq $count) 'portrait secondary selected'
    foreach ($index in 0..($count-1)) {
        $cell = Get-ProbeWindowCell -Index $index -Grid $grid
        Check ($cell.x -eq -1440 -and $cell.y -eq (-448 + $index * 579)) 'negative origin retained'
        Check ($cell.x + $grid.cellWidth -le 0 -and $cell.y + $grid.cellHeight -le 2112) 'cell inside secondary'
    }
}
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
Check ($actual.roleCount -eq 2 -and $actual.clientWidth -eq 960 -and $actual.clientHeight -eq 540) 'actual monitor read-only layout'
"PASS window-layout checks=$checks; no windows launched or moved"
$actual | ConvertTo-Json
