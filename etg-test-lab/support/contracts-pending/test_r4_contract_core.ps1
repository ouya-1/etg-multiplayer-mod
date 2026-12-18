$ErrorActionPreference='Stop'
if($PSVersionTable.PSVersion.Major -lt 7){throw 'PowerShell 7 required.'}
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$out=Join-Path $env:TEMP ('r4-contract-core-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
# Read only the historical source list; never invoke the deployed-binary gate.
$text=(git --no-optional-locks --no-lazy-fetch -C $project show '34fe8d50f:tests/test_r4_contracts.ps1') -join "`n"
if($LASTEXITCODE -ne 0){throw 'Missing historical R4 gate source'}
$block=[regex]::Match($text,'(?s)\$sources = @\((.*?)\r?\n\)\r?\n\$inputs =')
$matches=[regex]::Matches($block.Groups[1].Value,"\((Resolve-EtgmSrc|Join-Path) [^ ]+ '([^']+\.cs)'\)")
if(!$block.Success -or $matches.Count -ne 25){throw "Unexpected R4 source count: $($matches.Count)"}
$shared=@{'R4LegacyGoopReference.cs'='offline/World';'R5LegacyRetiringVisualReference.cs'='offline/Presentation';'R6LegacyIndexReference.cs'='offline/Gameplay';'StutterWorkloadVector.cs'='offline/World';'R1FaultEngine.cs'='offline/Networking';'TouchSubscriptionPairing.cs'='offline/World'}
$sources=@(foreach($m in $matches){
    $leaf=$m.Groups[2].Value
    if($m.Groups[1].Value -eq 'Resolve-EtgmSrc'){
        $hits=@(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Recurse -File -Filter $leaf)
        if($hits.Count -ne 1){throw "Expected one product member source: $leaf"}
        $hits[0].FullName
    } else {
        $p=if($shared.ContainsKey($leaf)){Join-Path $PSScriptRoot "../../$($shared[$leaf])/$leaf"}else{Join-Path $PSScriptRoot "../../contracts/fixtures/$leaf"}
        if(!(Test-Path -LiteralPath $p -PathType Leaf)){throw "Missing R4 companion $p"}
        $p
    }
})
foreach($source in $sources){Copy-Item -LiteralPath $source -Destination $out}
$frozen=@($sources|ForEach-Object {Join-Path $out (Split-Path $_ -Leaf)})
$exe=Join-Path $out 'R4ContractCore.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /codepage:65001 /langversion:5 "/out:$exe" @frozen *> (Join-Path $out 'compile.log')
if($LASTEXITCODE -ne 0){throw "R4 core compile failed: $out"}
& $exe $out | Tee-Object -FilePath (Join-Path $out 'result.log')
if($LASTEXITCODE -ne 0){throw "R4 core cases failed: $out"}
[ordered]@{status='CORE_CONTRACT_PASS';nativeUnityExecution=$false;
 scope='Existing R4 executable and legacy counterexamples only; not historical deployment identity, launcher gate, or real-game evidence';
 inputPaths=$sources} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "R4_CORE_EVIDENCE $out"
exit 0
