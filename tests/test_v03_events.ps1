#requires -Version 7.0
# V03：关键事件溢出的离线回归（managed 侧）。
# 真产品源整体编译：SteamSocketsTransport（事件队列/一次性 reported 标志/有界对账）、
# SteamSocketsNative（DTO + DescribeResult）、Transport/TransportPolicy/Protocol/ReliableStream/WorkScheduler。
# 假件：tests/steam-sockets/FakeBridgeExports.cs（DTO 级假桥，含 EgmNet_GetContextStatus 读数计数）。
# 夹具：tests/V03EventTests.cs（E01 溢出丢最旧、E02 上限边界、E03 不重报但计数可见、
# E04 终态通知只保住队列容量、E05 排空槽位纪律 + native 范围声明）。
# native 侧的 128 连接上限由 native/steamnet_bridge/tests/registry_fixture.cpp 的 Case08 覆盖。
param(
    [string]$OutputDirectory = '',
    [switch]$Smoke
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
    $OutputDirectory = Join-Path $root ("build/next-round/v03-events-{0}-{1}" -f $stamp, $suffix)
}
$out = [System.IO.Path]::GetFullPath($OutputDirectory)
$allowed = [System.IO.Path]::GetFullPath((Join-Path $root 'build/next-round'))
if (-not $out.StartsWith($allowed, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Output outside build/next-round: $out"
}
if (Test-Path -LiteralPath $out) {
    throw "Existing evidence is preserved: $out"
}
New-Item -ItemType Directory -Path $out -Force | Out-Null

$sources = New-Object System.Collections.Generic.List[string]
foreach ($relative in @(
        'src/EtgMultiplayerTransport.cs',
        'src/EtgMultiplayerTransportPolicy.cs',
        'src/EtgMultiplayerProtocol.cs',
        'src/EtgMultiplayerReliableStream.cs',
        'src/EtgMultiplayerWorkScheduler.cs',
        'src/EtgMultiplayerSteamSocketsNative.cs',
        'src/EtgMultiplayerSteamSocketsTransport.cs',
        'tests/steam-sockets/FakeBridgeExports.cs',
        'tests/V03EventTests.cs')) {
    $full = Join-Path $root $relative
    if (-not (Test-Path -LiteralPath $full)) { throw "missing source: $relative" }
    $sources.Add($full)
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

$exe = Join-Path $out 'V03EventTests.exe'
$compileArgs = @(
    '-nologo',
    '-codepage:65001',
    '-langversion:5',
    '-target:exe',
    '-main:EtgMultiplayer.V03EventMain',
    ('-out:' + $exe)
) + $sources

$compileTranscript = (& $csc @compileArgs 2>&1 | Out-String)
$compileExit = $LASTEXITCODE
Set-Content -LiteralPath (Join-Path $out 'compile.log') -Value $compileTranscript -Encoding utf8
if ($compileExit -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
    Write-Host $compileTranscript
    throw "V03 fixture did not compile (exit $compileExit)"
}

$runArgs = @()
if ($Smoke) { $runArgs += '--smoke' }
$runTranscript = (& $exe @runArgs 2>&1 | Out-String)
$runExit = $LASTEXITCODE
Set-Content -LiteralPath (Join-Path $out 'run.log') -Value $runTranscript -Encoding utf8
Write-Host $runTranscript

$summary = ($runTranscript -split "`r?`n" | Where-Object { $_ -match '^V03 checks=' } | Select-Object -First 1)
$failed = -1
if ($summary -match 'failures=(\d+)') { $failed = [int]$Matches[1] }
if ($null -eq $summary) { throw 'V03 run produced no summary line' }

$rows = foreach ($file in ($sources | Select-Object -Unique)) {
    $item = Get-Item -LiteralPath $file
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    [pscustomobject]@{ path = $item.FullName.Substring($root.Length + 1); sha256 = $hash.ToLower() }
}
$rows | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8

Write-Host ("V03 mode={0}" -f ($(if ($Smoke) { 'smoke' } else { 'full' })))
Write-Host ("V03_OUTPUT {0}" -f $out)

if ($runExit -ne 0 -or $failed -ne 0) {
    throw "V03 event overflow tests failed (failures=$failed exit=$runExit)"
}
