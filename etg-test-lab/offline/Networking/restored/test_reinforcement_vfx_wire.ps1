#requires -Version 7.0
param([string]$Out)
if (!$Out -and $env:ETGM_TEST_TEMP_OUTPUT -eq '1') { $Out = Join-Path ([IO.Path]::GetTempPath()) ('wire-reinforcement-' + [Guid]::NewGuid().ToString('N')) }
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = Get-Item -LiteralPath (Split-Path -Parent $Out)
$null = New-Item -ItemType Directory -Path $Out
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$sources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileWire.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerPacketSlice.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerReinforcementVfxWire.cs'),
    (Join-Path $PSScriptRoot '../fixtures/ReinforcementVfxWireTests.cs')
)
$exe = Join-Path $Out 'reinforcement-wire.exe'
$result = [ordered]@{ candidate=(& git -C $project rev-parse HEAD).Trim(); sources=$sources
    compilerExit=$null; testExit=$null; nativeExecuted=$false; cleanup='NOT_ATTEMPTED' }
try {
    & $compiler -nologo -noconfig -utf8output -langversion:5 -optimize+ -r:System.dll -r:System.Core.dll "-out:$exe" @sources 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { Get-Content -LiteralPath (Join-Path $Out 'compile.log') | Write-Output; throw 'Reinforcement wire compilation failed.' }
    & $exe 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $result.output = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    if ($LASTEXITCODE -ne 0 -or $result.output.Count -ne 1 -or
        $result.output[0] -cne 'REINFORCEMENT-VFX-WIRE PASS checks=294 nativeNetworkExecution=False') {
        throw 'Unexpected reinforcement wire test outcome.'
    }
} finally {
    if (Test-Path -LiteralPath $exe) {
        $item = Get-Item -LiteralPath $exe
        for ($ancestor = $item.Directory; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
        }
        if ((Get-Acl -LiteralPath $exe).Owner -ne [Security.Principal.WindowsIdentity]::GetCurrent().Name) {
            throw 'Output owner mismatch.'
        }
        if (@(Get-Process | Where-Object { $_.Path -eq $exe }).Count) { throw 'Test process still active.' }
        Remove-Item -LiteralPath $exe -Confirm:$false
    }
    $result.cleanup = 'REMOVED_GENERATED_EXECUTABLE'
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 4
}
