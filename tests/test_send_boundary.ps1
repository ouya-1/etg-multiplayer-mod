param(
    [string]$OutputDirectory = '',
    [string]$Case = '',
    [string]$Source = '',
    [string]$ProductDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\send-boundary-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output outside build/next-round.' }
if (Test-Path -LiteralPath $out) { throw 'Output exists, refusing overwrite.' }
$null = New-Item -ItemType Directory -Path $out
# 抽取源默认是当前产品源码；-Source 可换成冻结快照，用来做改前/改后对照。
$srcDir = (Resolve-Path -LiteralPath $ProductDirectory).Path
$source = if ($Source) { [IO.Path]::GetFullPath($Source) } else { Join-Path $srcDir 'EtgMultiplayerMod.cs' }
if (-not (Test-Path -LiteralPath $source)) { throw "Send boundary source not found: $source" }
# 抽取的是**上行唯一收口**（SendTo -> TrySendTo）与它用到的三个分类/闸门方法：
# 闸门顺序、每种结果的分账、Bulk 暂停、Sent 之后的记账都在这里。传输、peer 台账、
# 日志/分析都在夹具里，所以「原生退出后停发 / 未入表 opcode 拒绝 / 背压不试 native /
# 结果原样返回」这些契约可以离线跑。
$methods = @('SendTo', 'TrySendTo', 'InnerTypeOf', 'ChannelIdOf')
$body = [IO.File]::ReadAllText($source)
if ($body.Contains('private SendResult? RejectSendTo(')) { $methods += @('RejectSendTo', 'CompleteSendTo') }
. (Join-Path $PSScriptRoot 'ReflectionWorldProjection.ps1')
$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add("using System;`nusing System.Collections.Generic;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {")
foreach ($name in $methods) {
    if ($name -eq 'InnerTypeOf') {
        foreach ($node in (Get-FixtureInnerTypeOverloads $body)) { $pieces.Add($node.ToString()) }
        continue
    }
    $pattern = '(?ms)^        private [^\r\n]*\b' + [regex]::Escape($name) + '\b.*?^        \{.*?^        \}'
    $found = [regex]::Matches($body, $pattern)
    if ($found.Count -ne 1) { throw "Method extraction mismatch: $source $name ($($found.Count))" }
    $pieces.Add($found[0].Value)
}
$backpressure = [regex]::Match($body, '(?m)^        private float lastStateBackpressureAt\s*=[^;]+;')
if ($backpressure.Success) { $pieces.Add($backpressure.Value) }
# `InnerTypeOf` 读的两个常量在产品里是**别名**（其声明在别的 partial 文件，指向协议层那一份），
# 按名抽取，夹具不自己抄一份值。
$foreign = @(
    'src/EtgMultiplayerWorld.cs|(?m)^        private const byte MsgWorldEnvelope = [^\r\n]*;',
    'src/EtgMultiplayerWorld.cs|(?m)^        private const int WorldEnvelopeSize = [^\r\n]*;'
)
foreach ($entry in $foreign) {
    $foreignParts = $entry.Split('|')
    $foreignPath = Join-Path $srcDir ([IO.Path]::GetFileName($foreignParts[0]))
    $foreignFound = [regex]::Matches([IO.File]::ReadAllText($foreignPath), $foreignParts[1])
    if ($foreignFound.Count -ne 1) { throw "Constant extraction mismatch: $foreignPath ($($foreignFound.Count))" }
    $pieces.Add($foreignFound[0].Value)
}
$pieces.Add('} }')
$extracted = Join-Path $out 'SendBoundaryProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"), (New-Object Text.UTF8Encoding($false)))
$sources = @(
    (Join-Path $srcDir 'EtgMultiplayerTransport.cs'),
    (Join-Path $srcDir 'EtgMultiplayerSteamSocketsTransport.cs'),
    (Join-Path $srcDir 'EtgMultiplayerTransportPolicy.cs'),
    (Join-Path $srcDir 'EtgMultiplayerSteamSocketsNative.cs'),
    (Join-Path $srcDir 'EtgMultiplayerProtocol.cs'),
    (Join-Path $srcDir 'EtgMultiplayerReliableStream.cs'),
    (Join-Path $srcDir 'EtgMultiplayerWorkScheduler.cs'),
    (Join-Path $PSScriptRoot 'steam-sockets/FakeBridgeExports.cs'),
    (Join-Path $PSScriptRoot 'SendBoundaryTests.cs'),
    $extracted
)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'SendBoundaryTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 -target:exe "-out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Send boundary tests compile failed.' }
$log = if ($Case) { @(& $exe $Case) } else { @(& $exe) }
$code = $LASTEXITCODE
$log | Out-File -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$log | ForEach-Object { Write-Output $_ }
Write-Output "SEND_BOUNDARY_OUTPUT $out"
if ($code -ne 0) { throw 'Send boundary tests failed.' }
