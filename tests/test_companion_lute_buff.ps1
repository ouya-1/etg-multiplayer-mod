param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [switch]$ExpectRegression
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith($temp + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Reparse ancestor: $ancestor"
    }
    $parent = [IO.Path]::GetDirectoryName($ancestor)
    if ($parent -eq $ancestor) { break }
    $ancestor = $parent
}
$null = New-Item -ItemType Directory -Path $output
$extracted = Join-Path $output 'CompanionLuteBuffProductMethods.cs'
$wire = Join-Path $output 'CompanionsWire.cs'
$executable = Join-Path $output 'CompanionLuteBuffTests.exe'
$compileExit = -1
$testExit = -1
$testOutput = @()
$members = @('IsCompanionOrbital', 'ReadLocalCompanionState', 'SendCompanionChannel', 'SendCompanionState',
    'ApplyCompanionRecord', 'DriveCompanionProxy', 'DriveCompanionFollower', 'DriveCompanionOrbital',
    'AdvanceCompanionFrame', 'CompanionFrameDrift', 'ApplyCompanionFrame', 'ReadAscii',
    'DestroyCompanionProxy', 'SetCompanionProxyVisible')
try {
    $sources = @{}
    foreach ($file in @('EtgMultiplayerCompanions.cs', 'EtgMultiplayerCompanionsWire.cs', 'EtgMultiplayerProtocol.cs')) {
        $sources[$file] = if ($BaselineRevision) {
            $text = & git -C $project show ($BaselineRevision + ':src/' + $file)
            if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $file" }
            $text -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $project ('src\' + $file))) }
    }
    $source = $sources['EtgMultiplayerCompanions.cs']
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in $members) {
        $matches = [regex]::Matches($source, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    foreach ($name in @('LocalCompanion', 'CompanionProxy')) {
        $matches = [regex]::Matches($source, '(?ms)^        private sealed class ' + $name + '\b.*?^        \}')
        if ($matches.Count -ne 1) { throw "Class extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    foreach ($name in @('MsgCompanionState', 'CompanionKindActor', 'CompanionKindOrbital', 'CompanionKindOrbitalUpgrade',
        'CompanionKindHover', 'CompanionIdentityCapacity', 'CompanionPhaseBlend', 'CompanionOrbitQuantum',
        'CompanionStateInterval', 'CompanionDefinitionResendSeconds')) {
        $matches = [regex]::Matches($source, '(?m)^        private const [^;\r\n]*\b' + $name + '\b[^;]*;')
        if ($matches.Count -ne 1) { throw "Constant extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    $publishable = [regex]::Matches($source, '(?m)^        private readonly [^;\r\n]*\bcompanionPublishable\b[^;]*;')
    if ($publishable.Count -ne 1) { throw 'Sender list extraction mismatch' }
    $pieces.Add($publishable[0].Value)
    $field = [regex]::Matches($source, '(?ms)^        private static readonly FieldInfo companionLuteVfxField\s*=.*?;')
    if ($field.Count -gt 1 -or ($field.Count -eq 0 -and -not $BaselineRevision)) { throw 'Lute field extraction mismatch' }
    if ($field.Count -eq 1) { $pieces.Add($field[0].Value) }
    $orbitalField = [regex]::Matches($source, '(?ms)^        private static readonly FieldInfo companionOrbitalLuteVfxField\s*=.*?;')
    if ($orbitalField.Count -gt 1) { throw 'Orbital lute field extraction mismatch' }
    if ($orbitalField.Count -eq 1) { $pieces.Add($orbitalField[0].Value) }
    $revision = [regex]::Matches($sources['EtgMultiplayerProtocol.cs'], '(?m)^        public const byte Revision = (\d+);')
    if ($revision.Count -ne 1) { throw 'Protocol revision extraction mismatch' }
    $pieces.Add('private const byte ProtocolRevision = ' + $revision[0].Groups[1].Value + ';')
    $pieces.Add('} }')
    [IO.File]::WriteAllText($extracted, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($wire, $sources['EtgMultiplayerCompanionsWire.cs'], [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $fixture = Join-Path $PSScriptRoot 'CompanionLuteBuffTests.cs'
    $compilerOutput = @(& $compiler -nologo -codepage:65001 -langversion:5 "-out:$executable" $extracted $wire $fixture 2>&1)
    $compileExit = $LASTEXITCODE
    if ($compileExit -ne 0) { $compilerOutput | Write-Output; throw "Static CLR compilation failed: $compileExit" }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Write-Output
} finally {
    foreach ($path in @($executable, $extracted, $wire)) {
        $resolved = [IO.Path]::GetFullPath($path)
        if (-not $resolved.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes owned output' }
        if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Force }
    }
    $summary = [regex]::Match(($testOutput -join "`n"), 'COMPANION_LUTE_BUFF_STATIC_CLR checks=(\d+) failures=(\d+) native=false')
    [ordered]@{
        issue = 448
        sourceHead = $(if ($BaselineRevision) { $BaselineRevision } else { (& git -C $project rev-parse HEAD) })
        sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
        scope = 'EXTRACTED_MOD_SOURCE_SEND_RECORD_APPLY_DRAW_RETIRE_WITH_STUBBED_GAME_RESOURCE_AND_PARENT_BOUNDARIES'
        native = $false
        window = 'NOT_USED'
        extractedMethods = $members
        compileExit = $compileExit
        testExit = $testExit
        checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
        failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
        expectedRegression = [bool]$ExpectRegression
        cleanup = 'REMOVED_TEST_EXECUTABLE_AND_EXTRACTED_SOURCES'
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
if (-not $summary.Success) { throw 'Missing static CLR result' }
Write-Output ('COMPANION_LUTE_BUFF_RESULT ' + (Join-Path $output 'result.json'))
if ($ExpectRegression) {
    if ($testExit -eq 0 -or [int]$summary.Groups[2].Value -eq 0) { throw 'Expected baseline regression was not observed' }
} elseif ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Companion lute buff static CLR regression failed' }
