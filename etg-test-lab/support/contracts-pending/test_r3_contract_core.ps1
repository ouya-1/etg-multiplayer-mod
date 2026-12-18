$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$out = Join-Path $env:TEMP ('r3-contract-core-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$sources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerRecoveryReadiness.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerIncome.cs'),
    (Join-Path $project 'etg-test-lab/support/R3LegacyIncomeReference.cs'),
    (Join-Path $project 'etg-test-lab/support/R3ContractTests.cs'),
    (Join-Path $project 'etg-test-lab/support/R3ContractMain.cs')
)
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
