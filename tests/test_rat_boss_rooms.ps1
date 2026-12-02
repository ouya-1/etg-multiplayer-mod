param(
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $project ('build\rat-boss-rooms-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $run) { throw "OutputDirectory must be a fresh path: $run" }
[void](New-Item -ItemType Directory -Path $run)

$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wire = Join-Path $project 'src\EtgMultiplayerRatBossRoomsWire.cs'
$test = Join-Path $PSScriptRoot 'RatBossRoomsWireTests.cs'
$exe = Join-Path $run 'RatBossRoomsWireTests.exe'

try {
    & $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" `
        "-r:$framework\System.dll" "-r:$framework\System.Core.dll" $wire $test (Join-Path $project 'src/EtgMultiplayerPacketSlice.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $run" }
    $out = & $exe
    if ($LASTEXITCODE -ne 0) { throw "Tests failed: $out" }
    $out | Set-Content -LiteralPath (Join-Path $run 'result.log') -Encoding UTF8
    Write-Output $out
    Write-Output "RAT-BOSS-ROOMS-EVIDENCE $run"
} finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force -ErrorAction SilentlyContinue }
}
exit 0
