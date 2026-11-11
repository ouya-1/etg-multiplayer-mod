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
$extracted = Join-Path $output 'MajorDamageContextProductMethods.cs'
$ledger = Join-Path $output 'TransactionLedger.cs'
$executable = Join-Path $output 'MajorDamageContextTests.exe'
$compileExit = -1
$testExit = -1
$testOutput = @()
$members = @('MajorDamagePrefix', 'MajorBreakPrefix', 'SendEnvironmentRequest', 'BuildEnvironmentRequestPacket',
    'HandleEnvironmentRequest', 'ApplyEnvironmentRequest')
try {
    $sources = @{}
    foreach ($file in @('EtgMultiplayerEnvironment.cs', 'EtgMultiplayerProtocol.cs',
        'EtgMultiplayerTransactionLedger.cs', 'EtgMultiplayerCombat.cs', 'EtgMultiplayerCursePots.cs')) {
        $sources[$file] = if ($BaselineRevision) {
            $text = & git -C $project show ($BaselineRevision + ':src/' + $file)
            if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $file" }
            $text -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $project ('src\' + $file))) }
    }
    $source = $sources['EtgMultiplayerEnvironment.cs']
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in $members) {
        $matches = [regex]::Matches($source, '(?ms)^        (?:private|public) [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    $finite = [regex]::Matches($sources['EtgMultiplayerCombat.cs'], '(?ms)^        private static bool IsFinite\([^)]*\).*?^        \}')
    if ($finite.Count -ne 1) { throw 'Finite method extraction mismatch' }
    $pieces.Add($finite[0].Value)
    foreach ($name in @('PendingEnvironmentRequest', 'HostEnvironmentQueue')) {
        $matches = [regex]::Matches($source, '(?ms)^        private sealed class ' + $name + '\b.*?^        \}')
        if ($matches.Count -ne 1) { throw "Class extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    foreach ($name in @('MsgEnvironmentState', 'EnvironmentPacketSize', 'EnvironmentMinor', 'EnvironmentMajor',
        'EnvironmentObject', 'EnvironmentTableSpawn', 'EnvironmentChest', 'EnvironmentTrap', 'EnvironmentDamaged',
        'EnvironmentFlipRequest', 'EnvironmentTrapRequest', 'EnvironmentFlipDirectionOffset', 'EnvironmentSourceHostRequest',
        'EnvironmentAckApplied', 'EnvironmentAckTerminal', 'EnvironmentAckUnknown', 'EnvironmentAckBusy',
        'PendingHostRequestCapacity', 'PendingHostRequestPerConnection')) {
        $matches = [regex]::Matches($source, '(?m)^        private const [^;\r\n]*\b' + $name + '\b[^;]*;')
        if ($matches.Count -ne 1) { throw "Constant extraction mismatch: $name" }
        $pieces.Add($matches[0].Value)
    }
    $curseKind = [regex]::Matches($sources['EtgMultiplayerCursePots.cs'], '(?m)^        private const byte EnvironmentCursePot = [^;]+;')
    if ($curseKind.Count -ne 1) { throw 'Curse pot kind extraction mismatch' }
    $pieces.Add($curseKind[0].Value)
    $revision = [regex]::Matches($sources['EtgMultiplayerProtocol.cs'], '(?m)^        public const byte Revision = (\d+);')
    if ($revision.Count -ne 1) { throw 'Protocol revision extraction mismatch' }
    $pieces.Add('private const byte ProtocolRevision = ' + $revision[0].Groups[1].Value + ';')
    $pieces.Add('} }')
    [IO.File]::WriteAllText($extracted, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($ledger, $sources['EtgMultiplayerTransactionLedger.cs'], [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $fixture = Join-Path $PSScriptRoot 'MajorDamageContextTests.cs'
    $compilerOutput = @(& $compiler -nologo -codepage:65001 -langversion:5 "-out:$executable" $extracted $ledger $fixture 2>&1)
    $compileExit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output 'compile.log'), ($compilerOutput -join "`n"), [Text.UTF8Encoding]::new($false))
    if ($compileExit -ne 0) { $compilerOutput | Write-Output; throw "Static CLR compilation failed: $compileExit" }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output 'test.log'), ($testOutput -join "`n"), [Text.UTF8Encoding]::new($false))
    $testOutput | Write-Output
} finally {
    foreach ($path in @($executable, $extracted, $ledger)) {
        $resolved = [IO.Path]::GetFullPath($path)
        if (-not $resolved.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes owned output' }
        if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Force }
    }
    $summary = [regex]::Match(($testOutput -join "`n"), 'MAJOR_DAMAGE_CONTEXT_STATIC_CLR checks=(\d+) failures=(\d+) native=false')
    [ordered]@{
        issue = 450
        sourceHead = $(if ($BaselineRevision) { $BaselineRevision } else { (& git -C $project rev-parse HEAD) })
        sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
        scope = 'EXTRACTED_MOD_CAPTURE_CODEC_ADMISSION_APPLY_AND_REAL_LEDGER_WITH_MODELED_NATIVE_MAJOR_RULES'
        native = $false
        window = 'NOT_USED'
        extractedMethods = $members + 'IsFinite'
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
Write-Output ('MAJOR_DAMAGE_CONTEXT_RESULT ' + (Join-Path $output 'result.json'))
if ($ExpectRegression) {
    if ($testExit -eq 0 -or [int]$summary.Groups[2].Value -eq 0) { throw 'Expected baseline regression was not observed' }
} elseif ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Major damage context static CLR regression failed' }
