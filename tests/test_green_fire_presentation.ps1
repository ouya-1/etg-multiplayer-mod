param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [ValidateSet('', 'green-stun-bit-collision')][string]$Mutation = '',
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
    if (Test-Path -LiteralPath $ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reparse ancestor: $ancestor"
        }
    }
    $parent = [IO.Path]::GetDirectoryName($ancestor)
    if ($parent -eq $ancestor) { break }
    $ancestor = $parent
}
$null = New-Item -ItemType Directory -Path $output
$source = Join-Path $project 'src\EtgMultiplayerEnemyStatus.cs'
$body = if ($BaselineRevision) {
    $text = & git -C $project show ($BaselineRevision + ':src/EtgMultiplayerEnemyStatus.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline revision' }
    $text -join "`n"
} else { [IO.File]::ReadAllText($source) }
if ($Mutation) {
    if ($BaselineRevision) { throw 'Mutation requires current source.' }
    $from = 'private const byte StatusGreenFireBit = 0x40;'
    if ([regex]::Matches($body, [regex]::Escape($from)).Count -ne 1) { throw 'Green bit mutation site not unique.' }
    $body = $body.Replace($from, 'private const byte StatusGreenFireBit = 0x20;')
}
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Reflection; public partial class EtgMultiplayerPlugin {')
foreach ($name in @('ReadEnemyStatus', 'StatusEffectFor', 'SyncEnemyStatusVfx', 'TickBurningSparks', 'DropEnemyStatusVfx')) {
    $members = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($members.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($members[0].Value)
}
$members = [regex]::Matches($body, '(?ms)^        private sealed class EnemyStatusVfx\b.*?^        \}')
if ($members.Count -ne 1) { throw 'Class extraction mismatch: EnemyStatusVfx' }
$pieces.Add($members[0].Value)
foreach ($name in @('StatusCharmBit', 'StatusOtherTintBit', 'StatusStunVfxBit')) {
    $members = [regex]::Matches($body, '(?m)^        private const [^\r\n]*\b' + $name + ' = [^;]+;')
    if ($members.Count -ne 1) { throw "Constant extraction mismatch: $name" }
    $pieces.Add($members[0].Value)
}
$members = [regex]::Matches($body, '(?m)^        private const byte StatusGreenFireBit = [^;]+;')
if ($members.Count -eq 1) { $pieces.Add($members[0].Value) }
foreach ($name in @('StatusIdentifiers', 'OverrideColorSourcesField', 'ExtantStunVfxField')) {
    $members = [regex]::Matches($body, '(?ms)^        private static readonly [^\r\n]*\b' + $name + ' =\s*[^;]+;')
    if ($members.Count -ne 1) { throw "Field extraction mismatch: $name" }
    $pieces.Add($members[0].Value)
}
$statusBits = [regex]::Matches($body, '(?ms)^        private static readonly byte\[\] StatusBits =\s*[^;]+;')
if ($statusBits.Count -eq 1) { $pieces.Add($statusBits[0].Value) }
$pieces.Add('}')
$extracted = Join-Path $output 'GreenFireProductMethods.cs'
$executable = Join-Path $output 'GreenFirePresentationTests.exe'
[IO.File]::WriteAllText($extracted, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fixture = Join-Path $PSScriptRoot 'GreenFirePresentationTests.cs'
$compilerOutput = @(& $compiler -nologo -codepage:65001 -langversion:5 "-out:$executable" $extracted $fixture 2>&1)
$compilerExit = $LASTEXITCODE
if ($compilerExit -ne 0) {
    $compilerOutput | Write-Output
    throw "Green fire static CLR compile failed: $compilerExit"
}
$testOutput = @(& $executable 2>&1)
$testExit = $LASTEXITCODE
$testOutput | Write-Output
$summary = [regex]::Match(($testOutput -join "`n"), 'GREEN_FIRE_STATIC_CLR checks=(\d+) failures=(\d+) native=false')
if (-not $summary.Success) { throw 'Missing static CLR result' }
$result = [ordered]@{
    issue = 432
    sourceHead = $(if ($BaselineRevision) { $BaselineRevision } else { (& git -C $project rev-parse HEAD) })
    sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
    scope = 'EXTRACTED_PRODUCT_METHODS_WITH_FAKE_UNITY_BOUNDARIES'
    compileExit = $compilerExit
    testExit = $testExit
    checks = [int]$summary.Groups[1].Value
    failures = [int]$summary.Groups[2].Value
    failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
    mutation = $Mutation
    expectedRegression = [bool]$ExpectRegression
    native = $false
    window = 'NOT_USED'
    cleanup = 'PENDING'
}
foreach ($path in @($executable, $extracted)) {
    $resolved = [IO.Path]::GetFullPath($path)
    if (-not $resolved.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes owned output' }
    Remove-Item -LiteralPath $resolved -Force
}
$result.cleanup = 'REMOVED_TEST_EXECUTABLE_AND_EXTRACTED_SOURCE'
$result | ConvertTo-Json | Out-File -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
Write-Output ('GREEN_FIRE_RESULT ' + (Join-Path $output 'result.json'))
if ($ExpectRegression) {
    if ($testExit -eq 0 -or $result.failures -eq 0) { throw 'Expected baseline regression was not observed' }
} elseif ($testExit -ne 0 -or $result.failures -ne 0) { throw 'Green fire static CLR regression failed' }
