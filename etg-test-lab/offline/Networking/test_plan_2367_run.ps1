#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-difficulty-run-' + [Guid]::NewGuid().ToString('N'))
if ($out.StartsWith($project + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a TEMP directory outside the repository.'
}
$null = New-Item -ItemType Directory -Path $out
try {
    $exe = Join-Path $out 'DifficultyRunTests.exe'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

    # Match the class through its same-indent closing brace, excluding the Unity plugin partial.
    $source = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRun.cs') -Raw
    $wire = [regex]::Match($source, '(?ms)^(?<indent>[ \t]*)public static class DifficultyContinuationWire\b.*?^\k<indent>\}')
    if (-not $wire.Success) { throw 'DifficultyContinuationWire not found.' }
    $helper = Join-Path $out 'DifficultyContinuationWire.cs'
    Set-Content -LiteralPath $helper -Encoding utf8 -Value @"
using System;
using System.IO;
namespace EtgMultiplayer
{
$($wire.Value)
}
"@

    $sources = @(
        (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
        (Resolve-EtgmSrc 'EtgMultiplayerDifficultyWire.cs')
        $helper
        (Join-Path $PSScriptRoot 'DifficultyRunTests.cs')
    )
    & $csc /nologo /codepage:65001 /langversion:5 /target:exe "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_RUN compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_RUN tests failed.' }
}
finally {
    Remove-Item -LiteralPath $out -Recurse -Force
}
