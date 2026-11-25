param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$SourceRevision = ''
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Reparse ancestor: $ancestor"
    }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
New-Item -ItemType Directory -Path $output | Out-Null
$outputOwner = (Get-Acl -LiteralPath $output).Owner
$compileExit = -1
$testExit = -1
$testOutput = @()
$summary = $null
$generated = [Collections.Generic.List[string]]::new()
try {
    foreach ($name in @('EtgMultiplayerBossDialogue.cs', 'EtgMultiplayerBossDialogueWire.cs')) {
        $source = if ($SourceRevision) {
            $lines = @(& git -C $project show ($SourceRevision + ':src/' + $name))
            if ($LASTEXITCODE -ne 0) { throw "Cannot read source revision: $name" }
            $lines -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $project ('src/' + $name))) }
        $path = Join-Path $output $name
        [IO.File]::WriteAllText($path, $source, [Text.UTF8Encoding]::new($false))
        $generated.Add($path)
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $output 'boss-dialogue-order.exe'
    $generated.Add($executable)
    $fixture = Join-Path $PSScriptRoot 'review7-boss-dialogue-order.cs'
    $compileOutput = @(& $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$executable" @($generated | Where-Object { $_ -like '*.cs' }) $fixture 2>&1)
    $compileExit = $LASTEXITCODE
    $compileOutput | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8NoBOM
    if ($compileExit -ne 0) { $compileOutput | Write-Output; throw "Offline CLR compilation failed: $compileExit" }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8NoBOM
    $testOutput | Write-Output
    $summary = [regex]::Match(($testOutput -join "`n"), 'REVIEW7_BOSS_DIALOGUE_ORDER checks=(\d+) failures=(\d+) native=false')
} finally {
    $ancestor = $output
    while ($ancestor) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Cleanup reparse ancestor: $ancestor"
        }
        $ancestor = [IO.Path]::GetDirectoryName($ancestor)
    }
    if ((Get-Acl -LiteralPath $output).Owner -ne $outputOwner) { throw 'Output directory ownership changed' }
    $active = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
        $_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)
    })
    if ($active.Count -ne 0) { throw 'Generated output still has active consumers' }
    foreach ($generatedPath in $generated) {
        $resolvedPath = [IO.Path]::GetFullPath($generatedPath)
        if ([IO.Path]::GetDirectoryName($resolvedPath) -ine $output) { throw 'Cleanup escapes output directory' }
        if (-not (Test-Path -LiteralPath $resolvedPath)) { continue }
        $item = Get-Item -LiteralPath $resolvedPath -Force
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $resolvedPath).Owner -ne $outputOwner) { throw 'Generated file ownership or path changed' }
        Remove-Item -LiteralPath $resolvedPath -Force
    }
    [ordered]@{
        issue = 1644
        sourceRevision = $SourceRevision
        scope = 'FULL_BOSS_DIALOGUE_AND_WIRE_SOURCES_WITH_TEXT_BOX_GAME_OBJECT_AND_TRANSPORT_BOUNDARIES'
        native = $false
        window = 'NOT_USED'
        compileExit = $compileExit
        testExit = $testExit
        checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
        failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
        cleanup = 'REMOVED_COPIED_PRODUCT_SOURCES_AND_TEST_EXECUTABLE'
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
if (-not $summary.Success) { throw 'Missing CLR result' }
if ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Boss dialogue order regression failed' }
