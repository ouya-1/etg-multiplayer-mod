#requires -Version 7.0
param(
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build/birth-group-flush-seal-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$Out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite existing output: $Out" }
$null = New-Item -ItemType Directory -Path $Out

$sourceText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProjectiles.cs'))
function Extract-Block([string]$Signature) {
    $start = $sourceText.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing member: $Signature" }
    $open = $sourceText.IndexOf('{', $start)
    if ($open -lt 0) { throw "Missing body: $Signature" }
    $depth = 1
    $end = $open + 1
    while ($depth -gt 0 -and $end -lt $sourceText.Length) {
        if ($sourceText[$end] -eq '{') { $depth++ }
        elseif ($sourceText[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced block: $Signature" }
    return $sourceText.Substring($start, $end - $start)
}

$extracted = @(
    'using System;',
    'using System.Collections.Generic;',
    'namespace EtgMultiplayer',
    '{',
    '    public partial class EtgMultiplayerPlugin',
    '    {',
    (Extract-Block 'private sealed class BirthBatchMember'),
    (Extract-Block 'private byte[] ProjectileChunkScratch(int count)'),
    (Extract-Block 'private bool BroadcastProjectilePacket(byte[] packet)'),
    (Extract-Block 'private static double BirthGroupNowMs()'),
    (Extract-Block 'private bool FlushBirthGroupBatch(bool fallback)'),
    '    }',
    '}'
) -join "`n"
$generatedPath = Join-Path $Out 'FlushBirthGroupBatch.cs'
[IO.File]::WriteAllText($generatedPath, $extracted, [Text.UTF8Encoding]::new($false))

$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'csc.exe not found' }
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$exe = Join-Path $Out 'BirthGroupFlushSealTests.exe'
$compileArgs = @(
    '-nologo', '-noconfig', '-utf8output', '-langversion:5', '-define:PROJECTILE_REUSE', "-out:$exe",
    ('-r:' + (Join-Path $framework 'System.dll')),
    ('-r:' + (Join-Path $framework 'System.Core.dll')),
    $generatedPath,
    (Join-Path $project 'src/EtgMultiplayerBirthGroupPolicy.cs'),
    (Join-Path $project 'src/EtgMultiplayerProjectileWire.cs'),
    (Join-Path $project 'tests/BirthGroupFlushSealTests.cs')
)
$compileLog = @(& $csc @compileArgs 2>&1 | ForEach-Object { "$_" })
$compileLog | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
if ($LASTEXITCODE -ne 0) {
    $compileLog | ForEach-Object { Write-Host $_ }
    throw "Compilation failed (exit=$LASTEXITCODE)"
}

$runLog = @(& $exe 2>&1 | ForEach-Object { "$_" })
$testExit = $LASTEXITCODE
$runLog | Set-Content -LiteralPath (Join-Path $Out 'run.log') -Encoding utf8NoBOM
$checks = @($runLog | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
$failures = @($runLog | Where-Object { $_ -match '^FAIL ' })
$summary = @($runLog | Where-Object { $_ -match '^BIRTH-GROUP-FLUSH-SEAL checks=' })
if ($summary.Count -ne 1) { throw 'Test did not finish' }
$runLog | ForEach-Object { Write-Host $_ }
Write-Host ("BIRTH-GROUP-FLUSH-SEAL offline=" + ($(if ($testExit -eq 0 -and $failures.Count -eq 0) { 'PASS' } else { 'FAIL' })) + " checks=$checks failures=$($failures.Count) out=$Out")
if ($testExit -ne 0 -or $failures.Count -ne 0) { exit 1 }
exit 0
