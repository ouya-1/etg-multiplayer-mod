param([switch]$ExpectCurrentFailure)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root ('build/goop-op-field-width-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Force $out | Out-Null
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$source=Join-Path $root 'src/EtgMultiplayerGoopWire.cs'
$test=Join-Path $PSScriptRoot 'GoopOpFieldWidthTests.cs'
$text=[IO.File]::ReadAllText($source)
function Run-Case([string]$Name,[string]$SourceText,[bool]$ExpectedPass) {
    $inputPath=Join-Path $out ($Name+'.cs')
    $exe=Join-Path $out ($Name+'.exe')
    [IO.File]::WriteAllText($inputPath,$SourceText)
    & $csc /nologo -langversion:5 /target:exe "/out:$exe" $inputPath $test
    if($LASTEXITCODE -ne 0){throw "Compilation failed: $Name"}
    & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out ($Name+'.log')) | Write-Host
    $code=$LASTEXITCODE
    if(($code -eq 0) -ne $ExpectedPass){throw "Unexpected test result: $Name exit=$code expectedPass=$ExpectedPass"}
    return [ordered]@{name=$Name;exit=$code;expectedPass=$ExpectedPass;matched=$true}
}
$cases=@()
$cases+=Run-Case 'current' $text (-not $ExpectCurrentFailure)
if(-not $ExpectCurrentFailure) {
    $mutations=@(
        @{name='remaining-low-byte';old='ReadUInt32(data, start + at + 12) == 0u';new='data[start + at + 12] == 0u'},
        @{name='definition-low-byte';old='ReadUInt16(data, start + at + 16) >= definitionCount.Value';new='data[start + at + 16] >= definitionCount.Value'},
        @{name='definition-off-by-one';old='ReadUInt16(data, start + at + 16) >= definitionCount.Value';new='ReadUInt16(data, start + at + 16) > definitionCount.Value'},
        @{name='replay-zero-rejected';old='ReadUInt32(data, start + at + 12) == 0u && data[start + OpsFlagsOffset] != OpsFlagReplay';new='ReadUInt32(data, start + at + 12) == 0u'}
    )
    foreach($m in $mutations) {
        if(([regex]::Matches($text,[regex]::Escape($m.old))).Count -ne 1){throw "Mutation target not unique: $($m.name)"}
        $cases+=Run-Case $m.name ($text.Replace($m.old,$m.new)) $false
    }
}
[ordered]@{status='PASS';nativeUnityExecution=$false;expectCurrentFailure=[bool]$ExpectCurrentFailure;
    source=$source;sourceSha256=(Get-FileHash -Algorithm SHA256 $source).Hash;
    testSha256=(Get-FileHash -Algorithm SHA256 $test).Hash;cases=$cases} |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "GOOP_FIELD_WIDTH_RESULT $out"
exit 0
