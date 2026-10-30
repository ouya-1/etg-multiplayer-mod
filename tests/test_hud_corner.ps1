$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
# #389：右上角避让的纯函数离线测试（真源直接编译，无 Unity、无实机）。
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/hud-corner-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$inputs = [ordered]@{}
foreach ($path in @('src/EtgMultiplayerHudCorner.cs', 'tests/HudCornerTests.cs')) {
    $name = Split-Path -Leaf $path
    Copy-Item -LiteralPath (Join-Path $root $path) -Destination (Join-Path $out $name)
    $inputs[$path] = (Get-FileHash -LiteralPath (Join-Path $out $name)).Hash
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe' }
$exe = Join-Path $out 'hud-corner.exe'
& $csc -nologo -noconfig -langversion:5 -codepage:65001 -utf8output "-out:$exe" `
    (Join-Path $out 'EtgMultiplayerHudCorner.cs') (Join-Path $out 'HudCornerTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile failed (EtgMultiplayerHudCorner)' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'HUD-CORNER tests failed' }

# 接线检查：读产品源码，确认三处真实接线都在，而不是只有纯函数自洽。
$corner = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerHudCorner.cs'))
$avoid = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerHudCornerAvoidance.cs'))
$clock = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerClock.cs'))
$badge = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerVersionBadge.cs'))
$mod = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerMod.cs'))
if (-not $mod.Contains('TickHudCorner();')) { throw 'TickHudCorner is not called from Update' }
if (-not $clock.Contains('HudClockTop + hudCornerShift')) { throw 'clock does not apply hudCornerShift' }
if (-not $badge.Contains('VersionBadgeBoundsBelow(Screen.width, width, hudCornerShift)')) {
    throw 'version badge does not apply hudCornerShift'
}
# native-389g 实测：主菜单/大厅页上原生把 UI 相机整个关掉（Foyer.DoMainMenu），控件矩形仍算得出来
# 但一个像素都不画；缺了这道相机判据就会在这些页面凭空把时钟推下去。判据必须留在源码里。
if (-not $avoid.Contains('!camera.enabled') -or -not $avoid.Contains('camera.gameObject.activeInHierarchy')) {
    throw 'avoidance lost its disabled-render-camera guard (native-389g leaked the shift onto menu and lobby)'
}
# 父容器自己的矩形不算数：MetaCurrencyPanel 报 128x160 但下半部不画东西（native-389f 多推了 78 px）。
if (-not $avoid.Contains('hasVisibleChild')) {
    throw 'avoidance lost the visible-leaf rule (container panels overshoot the shift)'
}
# 只读：避让代码绝不能写原生控件的可见性/位置（那就是「改原生面板」而不是「避让」）。
foreach ($forbidden in @('.IsVisible =', '.RelativePosition =', '.Size =', 'Position =')) {
    if ($avoid.Contains($forbidden)) { throw ('avoidance code must stay read-only: ' + $forbidden) }
}
if ($avoid.Contains('.IsVisible =')) { throw 'avoidance must not touch native visibility' }
[ordered]@{passed=$true; nativeUnityExecution=$false; checks=26; wiringChecks=6;
    productBehaviour='read-only native rectangle, shift clock and badge only'} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "HUD-CORNER PASS $out"
