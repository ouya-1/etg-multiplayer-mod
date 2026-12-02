param(
    [string]$OutputDirectory = '',
    [string]$Case = '',
    [string]$BridgeSource = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\steam-admission-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output outside build/next-round.' }
if (Test-Path -LiteralPath $out) { throw 'Output exists, refusing overwrite.' }
$null = New-Item -ItemType Directory -Path $out
# 抽取源默认是当前产品源码；-BridgeSource 可换成冻结快照，用来做改前/改后对照（审查 R02 见证）。
$bridge = if ($BridgeSource) { [IO.Path]::GetFullPath($BridgeSource) } else { Join-Path $project 'src/EtgMultiplayerSteamBridge.cs' }
if (-not (Test-Path -LiteralPath $bridge)) { throw "Bridge source not found: $bridge" }
# 只抽取**产品准入方法本体**：这三个方法不引用 UnityEngine/Steamworks（角色、自己的
# SteamID、允许名单、日志都由夹具提供），因此整条准入控制流可以在离线夹具里跑。
$names = @('AdmitSteamIncoming', 'RefuseSteamIncoming', 'SteamIdText')
$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add("using System;`nusing System.Collections.Generic;`nusing System.Globalization;`nusing Steamworks;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {")
$body = [IO.File]::ReadAllText($bridge)
foreach ($name in $names) {
    $pattern = '(?ms)^        private [^\r\n]*\b' + [regex]::Escape($name) + '\([^\r\n]*\).*?^        \}'
    $found = [regex]::Matches($body, $pattern)
    if ($found.Count -ne 1) { throw "Method extraction mismatch: $bridge $name ($($found.Count))" }
    $pieces.Add($found[0].Value)
}
$pieces.Add('} }')
$extracted = Join-Path $out 'AdmissionProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"), (New-Object Text.UTF8Encoding($false)))
$sources = @(
    (Join-Path $project 'src/EtgMultiplayerTransport.cs'),
    (Join-Path $project 'src/EtgMultiplayerSteamSocketsTransport.cs'),
    (Join-Path $project 'src/EtgMultiplayerTransportPolicy.cs'),
    (Join-Path $project 'src/EtgMultiplayerSteamSocketsNative.cs'),
    (Join-Path $project 'src/EtgMultiplayerProtocol.cs'),
    (Join-Path $project 'src/EtgMultiplayerReliableStream.cs'),
    (Join-Path $PSScriptRoot 'steam-sockets/FakeBridgeExports.cs'),
    (Join-Path $PSScriptRoot 'steam-sockets/SteamAdmissionSdkDouble.cs'),
    (Join-Path $PSScriptRoot 'SteamConnectionRoomPolicyStub.cs'),
    (Join-Path $PSScriptRoot 'SteamAdmissionTests.cs'),
    $extracted
)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'SteamAdmissionTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 -target:exe "-out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Admission tests compile failed.' }
$log = if ($Case) { @(& $exe $Case) } else { @(& $exe) }
$code = $LASTEXITCODE
$log | Out-File -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$log | ForEach-Object { Write-Output $_ }
@($sources + @($bridge, $PSCommandPath)) |
    ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding utf8
Write-Output "STEAM_ADMISSION_OUTPUT $out"
if ($code -ne 0) { throw 'Admission tests failed.' }
