$ErrorActionPreference='Stop'
if($PSVersionTable.PSVersion.Major -lt 7){throw 'PowerShell 7 required.'}
$project=Split-Path $PSScriptRoot -Parent
$out=Join-Path $project ('build/r4-contract-core-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
# Reuse exactly the existing R4 gate's source set without executing its legacy
# PowerShell 5.1/deployed-binary gate. This is explicitly core-only evidence.
$gate=Join-Path $PSScriptRoot 'test_r4_contracts.ps1'
$text=[IO.File]::ReadAllText($gate)
$block=[regex]::Match($text,'(?s)\$sources = @\((.*?)\r?\n\)\r?\n\$inputs =')
if(-not $block.Success){throw 'Existing R4 source list not found'}
$matches=[regex]::Matches($block.Groups[1].Value,"\(Join-Path \`$(project|PSScriptRoot) '([^']+)'\)")
if($matches.Count -ne 24){throw "Unexpected R4 source count: $($matches.Count)"}
$sources=@(foreach($match in $matches){
    $base=if($match.Groups[1].Value -eq 'project'){$project}else{$PSScriptRoot}
    Join-Path $base $match.Groups[2].Value
})
$inputs=@((@($sources)+@($PSCommandPath,$gate))|ForEach-Object {Get-FileHash -Algorithm SHA256 -LiteralPath $_})
$inputs | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
foreach($source in $sources){Copy-Item -LiteralPath $source -Destination $out}
$frozen=@($sources|ForEach-Object {Join-Path $out (Split-Path $_ -Leaf)})
$exe=Join-Path $out 'R4ContractCore.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /codepage:65001 /langversion:5 "/out:$exe" @frozen *> (Join-Path $out 'compile.log')
if($LASTEXITCODE -ne 0){throw "R4 core compile failed: $out"}
& $exe $out | Tee-Object -FilePath (Join-Path $out 'result.log')
if($LASTEXITCODE -ne 0){throw "R4 core cases failed: $out"}
[ordered]@{status='CORE_CONTRACT_PASS';nativeUnityExecution=$false;
 scope='Existing R4 executable and legacy counterexamples only; not historical deployment identity, launcher gate, or real-game evidence';
 inputs=$inputs} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "R4_CORE_EVIDENCE $out"
exit 0
