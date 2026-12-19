#requires -Version 7.0
# V05 第 1 条：S3-02 兜底裸关 vs "查询之后、send/accept 之前"竞态的区别验收（离线）。
# 真产品源整体编译：SteamSocketsTransport（TryGetOwnedInfo / RefreshOwnershipForOperation /
# FinishMismatchedRecord / FinishGoneRecord / CloseRecord / TryAcceptIncoming / TrySend / CloseAll /
# Dispose）、SteamSocketsNative（DTO + DescribeResult + 错误码）、Transport/TransportPolicy/
# Protocol/ReliableStream/WorkScheduler。
# 假件：tests/steam-sockets/FakeBridgeExports.cs（DTO 级假桥；checked close 的句柄消失分支按
# 真 bridge cpp 同口径摘登记）。
# 夹具：tests/V05ContractTests.cs（A01 句柄复用只摘登记不关对象、B01 查询后 send 竞态、
# B02 查询后 accept 竞态、B03 查询失败不等于断开、B04 对端消失、C01 CloseAll/Dispose 全走 checked）。
param(
    [string]$OutputDirectory = '',
    [switch]$Smoke
)

$ErrorActionPreference = 'Stop'

function Assert-PlainScratch([string]$path) {
    for ($a=$path; $a; $a=Split-Path -Parent $a) {
        if ((Test-Path -LiteralPath $a) -and ((Get-Item -LiteralPath $a -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Linked scratch path: $a"
        }
    }
}

function Remove-OwnedScratch([string]$path,[string]$owner,[string[]]$names) {
    Assert-PlainScratch $path
    if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner changed.' }
    $files=@(Get-ChildItem -LiteralPath $path -Force)
    foreach ($f in $files) {
        if ($f.PSIsContainer -or ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $f.Name -notin $names -or (Get-Acl -LiteralPath $f.FullName).Owner -ne $owner) {
            throw "Unexpected scratch entry: $($f.FullName)"
        }
    }
    foreach ($f in $files) { [IO.File]::Delete($f.FullName) }
    [IO.Directory]::Delete($path,$false)
}

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$defaultOutput = [string]::IsNullOrWhiteSpace($OutputDirectory)
if ($defaultOutput) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ("v05-contracts-{0}-{1}" -f $stamp, $suffix)
}
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'Absolute output required.' }
$out = [System.IO.Path]::GetFullPath($OutputDirectory)
$allowed = if ($defaultOutput) { [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) }
            else { [IO.Path]::GetFullPath((Join-Path $env:TEMP 'next-round')) }
if ([IO.Path]::GetDirectoryName($out) -ine $allowed) {
    throw "Output must be a new direct child of the selected TEMP boundary: $out"
}
for ($ancestor = $out; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Linked output ancestor: $ancestor"
    }
}
if (Test-Path -LiteralPath $out) {
    throw "Existing evidence is preserved: $out"
}
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
try {

$sources = New-Object System.Collections.Generic.List[string]
foreach ($relative in @(
        'EtgMultiplayerTransport.cs',
        'EtgMultiplayerTransportPolicy.cs',
        'EtgMultiplayerProtocol.cs',
        'EtgMultiplayerReliableStream.cs',
        'EtgMultiplayerWorkScheduler.cs',
        'EtgMultiplayerSteamSocketsNative.cs',
        'EtgMultiplayerSteamSocketsTransport.cs',
        'etg-test-lab/support/steam-sockets/FakeBridgeExports.cs',
        'etg-test-lab/support/V05ContractTests.cs')) {
    $full = if ($relative -like 'etg-test-lab/*') { Join-Path $root $relative } else { Resolve-EtgmSrc $relative }
    if (-not (Test-Path -LiteralPath $full)) { throw "missing source: $relative" }
    $sources.Add($full)
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

$exe = Join-Path $out 'V05ContractTests.exe'
$compileArgs = @(
    '-nologo',
    '-codepage:65001',
    '-langversion:5',
    '-target:exe',
    '-main:EtgMultiplayer.V05ContractMain',
    ('-out:' + $exe)
) + $sources

$compileTranscript = (& $csc @compileArgs 2>&1 | Out-String)
$compileExit = $LASTEXITCODE
Set-Content -LiteralPath (Join-Path $out 'compile.log') -Value $compileTranscript -Encoding utf8
if ($compileExit -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
    Write-Host $compileTranscript
    throw "V05 fixture did not compile (exit $compileExit)"
}

$runArgs = @()
if ($Smoke) { $runArgs += '--smoke' }
$runTranscript = (& $exe @runArgs 2>&1 | Out-String)
$runExit = $LASTEXITCODE
Set-Content -LiteralPath (Join-Path $out 'run.log') -Value $runTranscript -Encoding utf8
Write-Host $runTranscript

$summary = ($runTranscript -split "`r?`n" | Where-Object { $_ -match '^V05 checks=' } | Select-Object -First 1)
$failed = -1
if ($summary -match 'failures=(\d+)') { $failed = [int]$Matches[1] }
if ($null -eq $summary) { throw 'V05 run produced no summary line' }

Write-Host ("V05 mode={0} nativeSdkVerified=false" -f ($(if ($Smoke) { 'smoke' } else { 'full' })))
Write-Host ("V05_CONTRACTS_OUTPUT {0}" -f $out)

if ($runExit -ne 0 -or $failed -ne 0) {
    throw "V05 contract tests failed (failures=$failed exit=$runExit)"
}
} finally {
    Remove-OwnedScratch $out $owner @('V05ContractTests.exe','compile.log','run.log')
}
