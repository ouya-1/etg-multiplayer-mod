param(
    [string]$OutputDirectory = '',
    [string]$Case = '',
    [string]$Source = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\checkpoint-sender-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output outside build/next-round.' }
if (Test-Path -LiteralPath $out) { throw 'Output exists, refusing overwrite.' }
$null = New-Item -ItemType Directory -Path $out
# 抽取源默认是当前产品源码；-Source 可换成冻结快照，用来做改前/改后对照。
$source = if ($Source) { [IO.Path]::GetFullPath($Source) } else { Join-Path $project 'src/EtgMultiplayerCheckpointTransfer.cs' }
if (-not (Test-Path -LiteralPath $source)) { throw "Checkpoint source not found: $source" }
# 只抽取**检查点发送游标本体**：它决定"哪一片算交出去了"。角色、传输、发送边界都由夹具提供，
# 所以 `WouldBlock 不推进游标` / `0.1s 不忙重试` / `健康 Sockets 连接抑制重复趟` 可以离线跑。
$methods = @('SendCheckpointChunks', 'BuildCheckpointPacket')
$classes = @('CheckpointSender')
$body = [IO.File]::ReadAllText($source)
$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add("using System;`nusing System.Collections.Generic;`nusing System.Security.Cryptography;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {")
foreach ($name in $methods) {
    $pattern = '(?ms)^        private [^\r\n]*\b' + [regex]::Escape($name) + '\b.*?^        \{.*?^        \}'
    $found = [regex]::Matches($body, $pattern)
    if ($found.Count -ne 1) { throw "Method extraction mismatch: $source $name ($($found.Count))" }
    $pieces.Add($found[0].Value)
}
foreach ($name in $classes) {
    $pattern = '(?ms)^        private sealed class ' + [regex]::Escape($name) + '\b.*?^        \}'
    $found = [regex]::Matches($body, $pattern)
    if ($found.Count -ne 1) { throw "Class extraction mismatch: $source $name ($($found.Count))" }
    $pieces.Add($found[0].Value)
}
$constBlock = '(?ms)^        private const byte MsgCheckpoint\b.*?^        private const int CheckpointHeaderSize\b[^\r\n]*;'
$foundConstants = [regex]::Matches($body, $constBlock)
if ($foundConstants.Count -ne 1) { throw "Constant extraction mismatch: $source ($($foundConstants.Count))" }
$pieces.Add($foundConstants[0].Value)
# `BuildCheckpointPacket` 用到的 `Magic` / `ProtocolRevision` 在产品里各自定义在别的 partial 文件
# （src/EtgMultiplayerMod.cs:48、src/EtgMultiplayerIdentity.cs:24），按名抽取，夹具不自己抄一份值。
$foreign = @(
    'src/EtgMultiplayerMod.cs|(?m)^        private const uint Magic = [^\r\n]*;',
    'src/EtgMultiplayerIdentity.cs|(?m)^        private const byte ProtocolRevision = [^\r\n]*;'
)
foreach ($entry in $foreign) {
    $foreignParts = $entry.Split('|')
    $foreignPath = Join-Path $project $foreignParts[0]
    $foreignFound = [regex]::Matches([IO.File]::ReadAllText($foreignPath), $foreignParts[1])
    if ($foreignFound.Count -ne 1) { throw "Constant extraction mismatch: $foreignPath ($($foreignFound.Count))" }
    $pieces.Add($foreignFound[0].Value)
}
$pieces.Add('} }')
$extracted = Join-Path $out 'CheckpointProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"), (New-Object Text.UTF8Encoding($false)))
$sources = @(
    (Join-Path $project 'src/EtgMultiplayerTransport.cs'),
    (Join-Path $project 'src/EtgMultiplayerSteamSocketsTransport.cs'),
    (Join-Path $project 'src/EtgMultiplayerTransportPolicy.cs'),
    (Join-Path $project 'src/EtgMultiplayerSteamSocketsNative.cs'),
    (Join-Path $project 'src/EtgMultiplayerProtocol.cs'),
    (Join-Path $project 'src/EtgMultiplayerReliableStream.cs'),
    (Join-Path $project 'src/EtgMultiplayerWorkScheduler.cs'),
    (Join-Path $project 'src/EtgMultiplayerBaselineTransfer.cs'),
    (Join-Path $PSScriptRoot 'steam-sockets/FakeBridgeExports.cs'),
    (Join-Path $PSScriptRoot 'CheckpointSenderTests.cs'),
    $extracted
)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'CheckpointSenderTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 -target:exe "-out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Checkpoint sender tests compile failed.' }
$log = if ($Case) { @(& $exe $Case) } else { @(& $exe) }
$code = $LASTEXITCODE
$log | Out-File -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$log | ForEach-Object { Write-Output $_ }
@($sources + @($source, $PSCommandPath)) |
    ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding utf8
Write-Output "CHECKPOINT_SENDER_OUTPUT $out"
if ($code -ne 0) { throw 'Checkpoint sender tests failed.' }
