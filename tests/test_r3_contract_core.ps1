$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\r3-contract-core-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$sources = @(
    'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerReliableStream.cs',
    'src/EtgMultiplayerRecoveryReadiness.cs', 'src/EtgMultiplayerIncome.cs',
    'tests/R3LegacyIncomeReference.cs', 'tests/R3ContractTests.cs', 'tests/R3ContractMain.cs'
) | ForEach-Object { Join-Path $project $_ }
$hashes = @((@($sources) + @($PSCommandPath)) | ForEach-Object { Get-FileHash -LiteralPath $_ })
$hashes | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }
$frozen = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
$exe = Join-Path $out 'R3ContractCore.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 "-out:$exe" @frozen *> (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "R3 core compile failed: $out" }
& $exe $out | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw "R3 core cases failed: $out" }
[ordered]@{
    status = 'CORE_CONTRACT_PASS'
    scope = 'Existing R3 executable: income/readiness/claim domain and legacy counterexamples only; not historical deployment identity or full launcher gate.'
    inputs = $hashes
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "R3_CORE_EVIDENCE $out"
