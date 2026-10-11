#requires -Version 7.0
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$baseline = Join-Path $root 'build/next-round/s4-review-20260929'
$fixtureRoot = Join-Path $root 'build/next-round/s4-fix-backup-20260929/tests'
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $root ('build/next-round/s4-witness-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
if (Test-Path -LiteralPath $out) { throw 'Existing evidence is preserved' }
$null = New-Item -ItemType Directory -Path $out
$frozen = Join-Path $baseline 's3/frozen'
$sources = @(
    'EtgMultiplayerGoopWire.cs', 'EtgMultiplayerBaselineTransfer.cs',
    'EtgMultiplayerWorkScheduler.cs', 'EtgMultiplayerTransport.cs',
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs'
) | ForEach-Object { Join-Path $frozen $_ }
$sources += Join-Path $baseline 's3/ProductMethods.cs'
$sources += Join-Path $fixtureRoot 'S3BaselineWitnesses.cs'
$sources += Join-Path $PSScriptRoot 'ReviewWitnesses.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'ReviewManaged.exe'
& $csc -nologo -warn:0 -codepage:65001 -langversion:5 -define:POST_FIX -target:exe `
    -main:EtgMultiplayer.ReviewMain "-out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Managed compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'review-managed.log')
if ($LASTEXITCODE -ne 0) { throw 'Managed witness expectations changed' }
$vcvars = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
$cpp = Join-Path $PSScriptRoot 'ReviewNative.cpp'
$nativeExe = Join-Path $out 'ReviewNative.exe'
$obj = Join-Path $out 'ReviewNative.obj'
$include = Join-Path $baseline 'native/tree/include'
$command = 'call "' + $vcvars + '" >nul && cl.exe /nologo /EHsc /std:c++14 /MT /O2 /DPOST_FIX /DWIN32_LEAN_AND_MEAN /DNOMINMAX "' +
    $cpp + '" /I"' + $include + '" /Fo"' + $obj + '" /Fe"' + $nativeExe + '" /link kernel32.lib user32.lib version.lib advapi32.lib'
& $env:ComSpec /d /c $command
if ($LASTEXITCODE -ne 0) { throw 'Native compilation failed' }
& $nativeExe | Tee-Object -FilePath (Join-Path $out 'review-native.log')
if ($LASTEXITCODE -ne 0) { throw 'Native witness expectations changed' }
$carryExe = Join-Path $out 'ReviewCarry.exe'
& $csc -nologo -warn:0 -codepage:65001 -langversion:5 -target:exe `
    -main:EtgMultiplayer.ReviewCarryMain "-out:$carryExe" `
    (Join-Path $baseline 'v04/V04RetransmitMethods.cs') `
    (Join-Path $fixtureRoot 'V04RetransmitWitness.cs') (Join-Path $PSScriptRoot 'ReviewCarry.cs')
if ($LASTEXITCODE -ne 0) { throw 'Carry compilation failed' }
& $carryExe | Tee-Object -FilePath (Join-Path $out 'review-carry.log')
if ($LASTEXITCODE -ne 0) { throw 'Carry witness expectations changed' }
$inputs = @($sources) + @(
    (Join-Path $baseline 'v04/V04RetransmitMethods.cs'),
    (Join-Path $fixtureRoot 'V04RetransmitWitness.cs'), $cpp, $PSCommandPath,
    (Join-Path $PSScriptRoot 'ReviewCarry.cs')
)
$inputs += Get-ChildItem -LiteralPath (Join-Path $baseline 'native/tree') -Recurse -File |
    ForEach-Object { $_.FullName }
Get-FileHash -LiteralPath $inputs -Algorithm SHA256 |
    Select-Object Path,Hash | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding utf8
Write-Host "S4_REVIEW_OUTPUT $out"
