param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$SourceDirectory = '',
    [string]$BaselineRevision = '',
    [ValidateSet('', 'green-stun-bit-collision')][string]$Mutation = '',
    [switch]$ExpectRegression
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
$sourceProject = Split-Path -Parent $SourceDirectory
$sourceHead = if ($BaselineRevision) { $BaselineRevision } else { (& git -C $sourceProject rev-parse HEAD) }
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or
    -not $output.StartsWith($temp + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be absolute and under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
function Assert-OutputPath {
    $ancestor = $output
    while ($ancestor) {
        if (Test-Path -LiteralPath $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Reparse ancestor: $ancestor"
            }
        }
        $ancestor = [IO.Path]::GetDirectoryName($ancestor)
    }
}
Assert-OutputPath
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$extracted = Join-Path $output 'GreenFireProductMethods.cs'
$executable = Join-Path $output 'GreenFirePresentationTests.exe'
$compilerExit = -1
$testExit = -1
$testOutput = @()
$cleanup = 'NOT_RUN'
try {
$source = Join-Path $SourceDirectory 'EtgMultiplayerEnemyStatus.cs'
$body = if ($BaselineRevision) {
    $text = & git -C $sourceProject show ($BaselineRevision + ':src/EtgMultiplayerEnemyStatus.cs')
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
$methods = @('ReadEnemyStatus', 'StatusEffectFor', 'SyncEnemyStatusVfx', 'TickBurningSparks', 'DropEnemyStatusVfx')
if ($body.Contains('StatusWolfDebuffBit')) { $methods += 'WolfDebuffVisualEffect' }
foreach ($name in $methods) {
    $members = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($members.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($members[0].Value)
}
$members = [regex]::Matches($body, '(?ms)^        private sealed class EnemyStatusVfx\b.*?^        \}')
if ($members.Count -ne 1) { throw 'Class extraction mismatch: EnemyStatusVfx' }
$pieces.Add($members[0].Value)
$constants = @('StatusCharmBit', 'StatusOtherTintBit', 'StatusStunVfxBit')
if ($body.Contains('StatusWolfDebuffBit')) { $constants += 'StatusWolfDebuffBit' }
foreach ($name in $constants) {
    $members = [regex]::Matches($body, '(?m)^        private const [^\r\n]*\b' + $name + ' = [^;]+;')
    if ($members.Count -ne 1) { throw "Constant extraction mismatch: $name" }
    $pieces.Add($members[0].Value)
}
$members = [regex]::Matches($body, '(?m)^        private const byte StatusGreenFireBit = [^;]+;')
if ($members.Count -eq 1) { $pieces.Add($members[0].Value) }
$fields = @('StatusIdentifiers', 'OverrideColorSourcesField', 'ExtantStunVfxField')
if ($body.Contains('StatusWolfDebuffBit')) { $fields += @('WolfStatusEffectsField', 'WolfStatusDataField') }
foreach ($name in $fields) {
    $members = [regex]::Matches($body, '(?ms)^        private static readonly [^\r\n]*\b' + $name + ' =\s*[^;]+;')
    if ($members.Count -eq 0 -and $name -ne 'StatusIdentifiers') { continue }
    if ($members.Count -ne 1) { throw "Field extraction mismatch: $name" }
    $pieces.Add($members[0].Value)
}
$statusBits = [regex]::Matches($body, '(?ms)^        private static readonly byte\[\] StatusBits =\s*[^;]+;')
if ($statusBits.Count -eq 1) { $pieces.Add($statusBits[0].Value) }
if ($body.Contains('StatusWolfDebuffBit')) {
    $members = [regex]::Matches($body, '(?m)^        private static AIActorDebuffEffect wolfDebuffVisualEffect;')
    if ($members.Count -ne 1) { throw 'Field extraction mismatch: wolfDebuffVisualEffect' }
    $pieces.Add($members[0].Value)
}
$pieces.Add('}')
[IO.File]::WriteAllText($extracted, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fixture = Join-Path $PSScriptRoot 'GreenFirePresentationTests.cs'
$compilerOutput = @(& $compiler -nologo -codepage:65001 -langversion:5 "-out:$executable" $extracted $fixture 2>&1)
$compilerExit = $LASTEXITCODE
$compilerOutput | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8NoBOM
if ($compilerExit -ne 0) {
    $compilerOutput | Write-Output
    throw "Green fire static CLR compile failed: $compilerExit"
}
$testOutput = @(& $executable 2>&1)
$testExit = $LASTEXITCODE
$testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8NoBOM
$testOutput | Write-Output
} finally {
try {
    Assert-OutputPath
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.Contains($output)))
    })
    if ($consumers.Count) { throw 'Output has active consumers' }
    foreach ($path in @($executable, $extracted)) {
        $resolved = [IO.Path]::GetFullPath($path)
        if ([IO.Path]::GetDirectoryName($resolved) -ne $output) { throw 'Cleanup escapes owned output' }
        if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Force }
    }
    $cleanup = 'REMOVED_TEST_EXECUTABLE_AND_EXTRACTED_SOURCE'
} catch { $cleanup = 'BLOCKED: ' + $_.Exception.Message }
$summary = [regex]::Match(($testOutput -join "`n"), 'GREEN_FIRE_STATIC_CLR checks=(\d+) failures=(\d+) native=false')
$result = [ordered]@{
    issue = 432
    sourceHead = $sourceHead
    sourceDirectory = $SourceDirectory
    sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
    scope = 'EXTRACTED_PRODUCT_METHODS_WITH_FAKE_UNITY_BOUNDARIES'
    excludedScope = 'WOLF_EFFECTS_EMPTY_AND_RESOURCE_LOOKUP_THROWS; NATIVE_ENGINE_AND_PIXELS'
    compileExit = $compilerExit
    testExit = $testExit
    checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
    failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
    failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
    mutation = $Mutation
    expectedRegression = [bool]$ExpectRegression
    native = $false
    window = 'NOT_USED'
    cleanup = $cleanup
}
$result | ConvertTo-Json | Out-File -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
if (-not $summary.Success) { throw 'Missing static CLR result' }
Write-Output ('GREEN_FIRE_RESULT ' + (Join-Path $output 'result.json'))
if ($ExpectRegression) {
    if ($testExit -eq 0 -or $result.failures -eq 0) { throw 'Expected baseline regression was not observed' }
} elseif ($testExit -ne 0 -or $result.failures -ne 0) { throw 'Green fire static CLR regression failed' }
