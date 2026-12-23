param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$assets = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../fixtures/assets/test-dungeon'))
if (-not (Test-Path -LiteralPath $assets -PathType Container)) {
    throw "BLOCKED_MISSING_ASSET: $assets (no compile, network access or output attempted)"
}
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1 for .NET Framework contract validation.' }
$project = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\r1-offline-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out
$sources = @(
    (Join-Path $PSScriptRoot 'R1EventJournal.cs'),
    (Join-Path $PSScriptRoot 'R1FaultEngine.cs'),
    (Join-Path $PSScriptRoot 'R1FixtureContractTests.cs'),
    (Join-Path $PSScriptRoot 'R1InputContractTests.cs'),
    (Join-Path $PSScriptRoot 'TestDungeonSchema.cs'),
    (Join-Path $PSScriptRoot 'TestCaseCatalog.cs'),
    (Join-Path $PSScriptRoot 'TestCaseActions.cs'),
    (Join-Path $project 'tools\R1UdpFaultProxy.cs'),
    (Join-Path $project 'tools\R1FaultController.cs'),
    (Join-Path $project 'tools\R1InputValidation.cs')
)
$inputs = @($sources) + @($PSCommandPath) + @(Get-ChildItem -LiteralPath $assets -File -Recurse | ForEach-Object FullName)
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }
Copy-Item -LiteralPath $assets -Destination (Join-Path $out 'assets') -Recurse
$dll = Join-Path $out 'R1FixtureContracts.dll'
$frozenSources = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
$compilerOutput = & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 `
    -codepage:65001 -target:library "-out:$dll" -r:System.Web.Extensions.dll @frozenSources 2>&1
$compilerOutput | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "Offline fixture compile failed: $out`n$compilerOutput" }
Add-Type -Path $dll
$failures = [R1FixtureContractTests]::Run($out, (Join-Path $out 'assets'))
[pscustomobject]@{schema=1; infraResult=$(if ($failures) {'FAIL'} else {'PASS'}); productResult='NOT_RUN'
    evidenceLevel='fixture-contracts-and-real-loopback-udp'; gameLaunched=$false; failures=$failures; output=$out} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding UTF8
Get-Content -LiteralPath (Join-Path $out 'contracts.tsv') | Select-Object -Last 8
Write-Output "R1_OFFLINE $out"
if ($failures) { exit 1 }
