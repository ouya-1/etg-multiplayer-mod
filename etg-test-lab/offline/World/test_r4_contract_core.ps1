$ErrorActionPreference='Stop'
if($PSVersionTable.PSVersion.Major -lt 7){throw 'PowerShell 7 required.'}
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$out=Join-Path $env:TEMP ('r4-contract-core-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
# Read only the historical source list; never invoke the deployed-binary gate.
$text=(git --no-optional-locks --no-lazy-fetch -c protocol.allow=never -C $project show '34fe8d50f:tests/test_r4_contracts.ps1') -join "`n"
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
# R5-P08 covers both boundaries: keep actual pre-#790 acceptance, and require
# current rejection of the 40-byte shape. Only the scratch copy is adapted.
$olds=(git --no-optional-locks --no-lazy-fetch -c protocol.allow=never -C $project show '1cc2c899f:src/EtgMultiplayerProjectileDescriptor.cs') -join [char]10
if($LASTEXITCODE -ne 0){throw 'Missing local pre-#790 Hello policy'}
$shape=[regex]::Matches($olds,'(?ms)^        public static bool IsHelloShape\(byte\[\] data, byte revision\).*?^        \}')
$sizes=[regex]::Matches($olds,'(?m)^        public const int (?:LegacyHelloSize|HelloSize) = \d+;$')
if($shape.Count -ne 1 -or $sizes.Count -ne 2){throw 'Ambiguous historical Hello projection'}
foreach($source in $sources){
    if((Split-Path $source -Leaf) -cne 'R4GoopContractTests.cs'){Copy-Item -LiteralPath $source -Destination $out;continue}
    $fixture=[IO.File]::ReadAllText($source)
    $predicate='acceptsCurrent && acceptsLegacy && rejectsForeign && rejectsTruncated,'
    if([regex]::Matches($fixture,[regex]::Escape($predicate)).Count -ne 1){throw 'Unexpected original R5-P08 predicate'}
    $probe='bool acceptsLegacy = ContentManifest.IsHelloShape(legacy, Revision);'
    if([regex]::Matches($fixture,[regex]::Escape($probe)).Count -ne 1){throw 'Unexpected R5-P08 trailer probe location'}
    $fixture=$fixture.Replace($probe,$probe + [char]10 +
        '        byte[] truncatedTrailer = HelloProbe(ContentManifest.HelloSize + 16, Revision);' + [char]10 +
        '        Array.Resize(ref truncatedTrailer, truncatedTrailer.Length - 1);' + [char]10 +
        '        bool rejectsTruncatedTrailer = !ContentManifest.IsHelloShape(truncatedTrailer, Revision);')
    $fixture=$fixture.Replace($predicate,'acceptsCurrent && !acceptsLegacy && rejectsForeign && rejectsTruncated && rejectsTruncatedTrailer && ContentManifest.IsHelloShape(HelloProbe(ContentManifest.HelloSize + 16, Revision), Revision) && !ContentManifest.IsHelloShape(HelloProbe(ContentManifest.HelloSize + 16, (byte)(Revision - 1)), Revision) && HistoricalR5Hello.IsHelloShape(HelloProbe(HistoricalR5Hello.HelloSize, Revision), Revision) && HistoricalR5Hello.IsHelloShape(legacy, Revision) && !HistoricalR5Hello.IsHelloShape(foreignLegacy, Revision) && !HistoricalR5Hello.IsHelloShape(truncated, Revision),')
    $fixture=$fixture.Replace('join packet shape accepts the fingerprinted hello and both shapes only under this revision','current join shape rejects 40-byte Hello; pre-#790 admits its 40-byte shape only on the matching revision')
    $fixture=$fixture.Replace('" truncatedRejected=" + rejectsTruncated','" truncatedRejected=" + rejectsTruncated + " truncatedTrailerBytes=" + truncatedTrailer.Length + " truncatedTrailerRejected=" + rejectsTruncatedTrailer')
    $fixture += [char]10 + 'internal static class HistoricalR5Hello {' + (($sizes | ForEach-Object Value) -join [char]10) + [char]10 + $shape[0].Value + [char]10 + '}'
    [IO.File]::WriteAllText((Join-Path $out 'R4GoopContractTests.cs'),$fixture,[Text.UTF8Encoding]::new($false))
}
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
