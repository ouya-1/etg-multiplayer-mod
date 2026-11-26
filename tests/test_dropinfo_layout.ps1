param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$OutputDirectory = '',
    [string]$Compiler = 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe'
)
$ErrorActionPreference = 'Stop'

$layoutSrc = Join-Path $SourceRoot 'src/EtgMultiplayerDropInfoLayout.cs'
$panelSrc = Join-Path $SourceRoot 'src/EtgMultiplayerDropInfoPanel.cs'
$testSrc = Join-Path $SourceRoot 'tests/DropInfoLayoutTests.cs'

$panelText = Get-Content -LiteralPath $panelSrc -Raw
$sig = 'private static string CleanDropInfoText('
$start = $panelText.IndexOf($sig, [StringComparison]::Ordinal)
if ($start -lt 0) { throw "Missing: $sig" }
$open = $panelText.IndexOf('{', $start)
$depth = 0
$end = -1
for ($i = $open; $i -lt $panelText.Length; $i++) {
    if ($panelText[$i] -eq '{') { $depth++ }
    elseif ($panelText[$i] -eq '}') {
        $depth--
        if ($depth -eq 0) { $end = $i; break }
    }
}
if ($end -lt 0) { throw "Unclosed: $sig" }
$cleanMethod = $panelText.Substring($start, $end - $start + 1).Replace('private static string CleanDropInfoText(', 'public static string Run(')

$cleanup = $false
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm-dropinfo-layout-' + [guid]::NewGuid().ToString('N'))
    $cleanup = $true
}
$null = New-Item -ItemType Directory -Force -Path $OutputDirectory
try {
    $cleanWrapperCs = Join-Path $OutputDirectory 'CleanDropInfoTextCheck.cs'
    $exePath = Join-Path $OutputDirectory 'DropInfoLayoutTests.exe'
    $wrapperCode = "using System;`nusing System.Text;`npublic static class CleanDropInfoTextCheck`n{`n    " + $cleanMethod + "`n}"
    [IO.File]::WriteAllText($cleanWrapperCs, $wrapperCode, [Text.UTF8Encoding]::new($false))
    $compileOut = @(& $Compiler -nologo -utf8output -codepage:65001 -langversion:5 -target:exe "-out:$exePath" $layoutSrc $cleanWrapperCs $testSrc 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $compileOut | ForEach-Object { Write-Output $_ }
        throw 'DROP_INFO_LAYOUT_COMPILE_FAILED'
    }
    $runOut = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $runOut) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($runOut -match '^DROP-INFO-LAYOUT checks=\d+ failures=0$')) {
        throw 'DROP_INFO_LAYOUT_TESTS_FAILED'
    }
} finally {
    if ($cleanup -and (Test-Path -LiteralPath $OutputDirectory)) {
        Remove-Item -LiteralPath $OutputDirectory -Recurse -Force
    }
}
