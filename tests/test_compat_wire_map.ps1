#requires -Version 7.0
param([switch]$InvertOrder, [string]$SourceRoot=(Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $SourceRoot).Path
$src=Join-Path $root 'src'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run=New-OfflineFixture '' 'etgm-compat-wiremap-'
$out=$run.Scratch
try {
$database=([IO.File]::ReadAllText((Join-Path $root 'docs/current/gun-sync-discovery-20261017/resource-verification.json')) | ConvertFrom-Json).database
$bits=($database.entries | Sort-Object index | ForEach-Object {if($_.class -eq 'null' -or $null -eq $_.class){'0'}else{'1'}}) -join ''
$oracle=Join-Path $out 'slots.txt'; [IO.File]::WriteAllText($oracle,$bits)
$map=Join-Path $src 'EtgMultiplayerCompatWireMap.cs'
if($InvertOrder){
    $text=[IO.File]::ReadAllText($map); $from='new SortedDictionary<string,int>(StringComparer.Ordinal)'
    if(!$text.Contains($from)){throw 'Control not applicable'}
    $map=Join-Path $out 'Reversed.cs'; [IO.File]::WriteAllText($map,$text.Replace($from,'new SortedDictionary<string,int>(new ReverseOrder())').Replace('internal const int FirstExternal','private sealed class ReverseOrder : IComparer<string> { public int Compare(string x,string y) { return string.CompareOrdinal(y,x); } } internal const int FirstExternal'))
}
$previousMaps = foreach ($previous in @(@('1356d2c1','Pr06'), @('120ca76b','Pr07'), @('f7264976','WorldDraft'), @('f74ec9da','Pr08'), @('c2b617ed','Pr09Draft'), @('e1dee0ab','Pr09'))) {
    $prior = & git -C $root show "$($previous[0]):src/EtgMultiplayerCompatWireMap.cs"
    if ($LASTEXITCODE) { throw "$($previous[1]) source is unavailable" }
    $priorFile = Join-Path $out ($previous[1] + 'Map.cs')
    [IO.File]::WriteAllText($priorFile, (($prior -join "`n").Replace('CompatPickupWireMap',($previous[1] + 'PickupWireMap'))))
    $priorFile
}
$exe=Join-Path $out 'wiremap.exe'
$inputs=@('/nologo','/langversion:5','/codepage:65001','/target:exe',"/out:$exe",$map) + $previousMaps + @((Join-Path $src 'EtgMultiplayerCompatCatalogHello.cs'),(Join-Path $src 'EtgMultiplayerCompatPickups.cs'),(Join-Path $PSScriptRoot 'CompatWireMapTests.cs'))
# Only adapt the test call site: PR09's production receiver still runs its intact five-argument gate.
if ([IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerCompatCatalogHello.cs')).Contains('bool extended,')) { $inputs += '/define:PR09_MATCHES' }
$compile=Invoke-OfflineFixtureProcess $run "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" $inputs 'compile-wiremap'
if($compile.ExitCode){throw "Compile failed (not a behavioral control):`n$($compile.Text)"}
$test=Invoke-OfflineFixtureProcess $run $exe @($oracle) 'exercise-wiremap'; $test.Text
} finally { Remove-OfflineFixtureScratch $run }
exit $test.ExitCode
