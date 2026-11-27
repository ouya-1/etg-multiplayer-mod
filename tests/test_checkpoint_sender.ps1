param(
    [string]$OutputDirectory = '',
    [string]$Case = '',
    [string]$Source = '',
    [string]$SourceDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Use PowerShell 7 with -NoProfile.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) {
    $SourceDirectory = if ($Source) { Split-Path -Parent ([IO.Path]::GetFullPath($Source)) } else { Join-Path $project 'src' }
}
$src = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\checkpoint-sender-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output outside build/next-round.' }
if (Test-Path -LiteralPath $out) { throw 'Output exists, refusing overwrite.' }
$null = New-Item -ItemType Directory -Path $out
# 抽取源默认是当前产品源码；-Source 可换成冻结快照，用来做改前/改后对照。
$source = if ($Source) { [IO.Path]::GetFullPath($Source) } else { Join-Path $src 'EtgMultiplayerCheckpointTransfer.cs' }
if (-not (Test-Path -LiteralPath $source)) { throw "Checkpoint source not found: $source" }
# 只抽取**检查点发送游标本体**：它决定"哪一片算交出去了"。角色、传输、发送边界都由夹具提供，
# 所以 `WouldBlock 不推进游标` / `0.1s 不忙重试` / `健康 Sockets 连接抑制重复趟` 可以离线跑。
$methods = @('SendCheckpointChunks', 'BuildCheckpointPacket')
$classes = @('CheckpointSender')
$body = [IO.File]::ReadAllText($source)
$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add("using System;`nusing System.Collections.Generic;`nusing System.Globalization;`nusing System.Security.Cryptography;`nusing Steamworks;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {")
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
    'EtgMultiplayerMod.cs|(?m)^        private const uint Magic = [^\r\n]*;',
    'EtgMultiplayerMod.cs|(?m)^        internal enum TransportKind \{[^\r\n]*\}',
    'EtgMultiplayerIdentity.cs|(?m)^        private const byte ProtocolRevision = [^\r\n]*;'
)
foreach ($entry in $foreign) {
    $foreignParts = $entry.Split('|')
    $foreignPath = Join-Path $src $foreignParts[0]
    $foreignFound = [regex]::Matches([IO.File]::ReadAllText($foreignPath), $foreignParts[1])
    if ($foreignFound.Count -ne 1) { throw "Constant extraction mismatch: $foreignPath ($($foreignFound.Count))" }
    $pieces.Add($foreignFound[0].Value)
}
$legacyPath = Join-Path $src 'EtgMultiplayerSteamTransport.cs'
$legacy = [regex]::Matches([IO.File]::ReadAllText($legacyPath), '(?ms)^        private sealed class SteamP2PTransport : ITransport\r?\n        \{.*?^        \}')
if ($legacy.Count -ne 1) { throw "Legacy adapter extraction mismatch: $legacyPath ($($legacy.Count))" }
$pieces.Add($legacy[0].Value)
$pieces.Add('} }')
$extracted = Join-Path $out 'CheckpointProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"), (New-Object Text.UTF8Encoding($false)))
$legacyFixture = Join-Path $PSScriptRoot 'SteamLegacyDeliveryTests.cs'
$sdkFakes = [regex]::Matches([IO.File]::ReadAllText($legacyFixture), '(?ms)\A.*?(?=^namespace EtgMultiplayer\b)')
if ($sdkFakes.Count -ne 1) { throw "Legacy SDK fixture extraction mismatch: $legacyFixture ($($sdkFakes.Count))" }
$fakeSource = Join-Path $out 'CheckpointLegacySdkFakes.cs'
[IO.File]::WriteAllText($fakeSource, $sdkFakes[0].Value)
$sources = @(
    (Join-Path $src 'EtgMultiplayerTransport.cs'),
    (Join-Path $src 'EtgMultiplayerSteamSocketsTransport.cs'),
    (Join-Path $src 'EtgMultiplayerTransportPolicy.cs'),
    (Join-Path $src 'EtgMultiplayerSteamSocketsNative.cs'),
    (Join-Path $src 'EtgMultiplayerSteamLobby.cs'),
    (Join-Path $src 'EtgMultiplayerProtocol.cs'),
    (Join-Path $src 'EtgMultiplayerReliableStream.cs'),
    (Join-Path $src 'EtgMultiplayerWorkScheduler.cs'),
    (Join-Path $src 'EtgMultiplayerBaselineTransfer.cs'),
    (Join-Path $PSScriptRoot 'steam-sockets/FakeBridgeExports.cs'),
    (Join-Path $PSScriptRoot 'CheckpointSenderTests.cs'),
    $fakeSource,
    $extracted
)
$deflate = Join-Path $src 'EtgMultiplayerCheckpointDeflate.cs'
if (Test-Path -LiteralPath $deflate) { $sources += $deflate }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'CheckpointSenderTests.exe'
Write-Output "CHECKPOINT_SENDER_SOURCE $source"
Write-Output "CHECKPOINT_SENDER_SOURCE_DIRECTORY $src"
Write-Output "CHECKPOINT_SENDER_OUTPUT $out"
$compileLog = @(& $compiler -nologo -codepage:65001 -langversion:5 -target:exe "-out:$exe" @sources)
$compileCode = $LASTEXITCODE
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
$compileLog | ForEach-Object { Write-Output $_ }
if ($compileCode -ne 0) { throw 'Checkpoint sender tests compile failed.' }
$log = if ($Case) { @(& $exe $Case) } else { @(& $exe) }
$code = $LASTEXITCODE
$log | Out-File -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$log | ForEach-Object { Write-Output $_ }
if ($code -ne 0) { throw 'Checkpoint sender tests failed.' }
