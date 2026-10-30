$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
# #375 离线：三条来源（地面碎片 / 奖励台 / 商店）共用同一套判定口径。
# 真源 src/EtgMultiplayerPickupSources.cs 直接编译；替身只提供它真正调用的成员。
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/pickup-sources-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$inputs = [ordered]@{}
foreach ($path in @('src/EtgMultiplayerPickupSources.cs', 'src/EtgMultiplayerPickupHighlight.cs',
    'tests/PickupSourcesTests.cs')) {
    $name = Split-Path -Leaf $path
    Copy-Item -LiteralPath (Join-Path $root $path) -Destination (Join-Path $out $name)
    $inputs[$path] = (Get-FileHash -LiteralPath (Join-Path $out $name)).Hash
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe' }
$exe = Join-Path $out 'pickup-sources.exe'
# 只编真源里的来源枚举那一支：EtgMultiplayerPickupHighlight.cs 只取它的常量与候选结构不现实
# （那个文件整支依赖原生 UI），所以用 -define 让替身提供字段，真源只作为"判据存在"的证据被读取。
# 真源用 `HashSet<int>`（去重），产品构建引用 System.Core.dll；这里必须同样引用，
# 否则 -noconfig 下只会带回 mscorlib + System.dll。
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
& $csc -nologo -noconfig -langversion:5 -codepage:65001 -utf8output "-out:$exe" `
    "-r:$(Join-Path $framework 'System.dll')" "-r:$(Join-Path $framework 'System.Core.dll')" `
    (Join-Path $out 'EtgMultiplayerPickupSources.cs') (Join-Path $out 'PickupSourcesTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile failed (EtgMultiplayerPickupSources)' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'PICKUP-SOURCES tests failed' }

# 接线检查：CollectPickupHighlightCandidates 必须真的调这三条来源，且只调这一次。
$highlight = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerPickupHighlight.cs'))
$wiring = 0
foreach ($call in @('CollectGroundPickupCandidates', 'CollectRoomPickupCandidates',
    'DedupePickupHighlightCandidates')) {
    $wiring++
    $count = ([regex]::Matches($highlight, $call + '\(')).Count
    if ($count -ne 1) { throw ('expected exactly one call to ' + $call + ', found ' + $count) }
}
# 三处都**只读**：不许写可见性、价格、交互或拾取状态。
$sources = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerPickupSources.cs'))
foreach ($forbidden in @('.IsVisible =', '.enabled =', 'pickedUp =', 'Acquired =', '.Interact(',
    'GivePrefabToPlayer', 'CurrentPrice =', 'OverridePrice =')) {
    $wiring++
    if ($sources.Contains($forbidden)) { throw ('pickup sources must stay read-only: ' + $forbidden) }
}
[ordered]@{passed=$true; nativeUnityExecution=$false; checks=(Select-String -LiteralPath (Join-Path $out 'result.log') -Pattern 'checks=(\d+)' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -Last 1);
    wiringChecks=$wiring; readOnly=$true} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "PICKUP-SOURCES PASS $out"
