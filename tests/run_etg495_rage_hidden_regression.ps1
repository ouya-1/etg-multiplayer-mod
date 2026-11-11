[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$BaselineRevision,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Output must be a new directory directly under TEMP' }
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }

function Get-Block([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing source member: $signature" }
    $brace = $text.IndexOf('{', $start)
    $depth = 0
    for ($offset = $brace; $offset -lt $text.Length; $offset++) {
        if ($text[$offset] -eq '{') { $depth++ }
        elseif ($text[$offset] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($start, $offset - $start + 1) }
        }
    }
    throw "Unterminated member: $signature"
}

function Get-Parts([string]$revision) {
    $texts = @{}
    foreach ($file in @('EtgMultiplayerMeters.cs', 'EtgMultiplayerPlayerPresentation.cs', 'EtgMultiplayerMeterWire.cs')) {
        if ($revision) {
            $lines = & git -C $project show "${revision}:src/$file"
            if ($LASTEXITCODE -ne 0) { throw "Cannot read $revision`:src/$file" }
            $texts[$file] = $lines -join "`n"
        }
        else { $texts[$file] = [IO.File]::ReadAllText((Join-Path $SourceRoot $file)) }
    }
    $meters = $texts['EtgMultiplayerMeters.cs']
    $presentation = $texts['EtgMultiplayerPlayerPresentation.cs']
    $start = $meters.IndexOf('private readonly MeterTable meterTable', [StringComparison]::Ordinal)
    $end = $meters.IndexOf('private static FieldInfo rageFlagField;', $start, [StringComparison]::Ordinal)
    $parts = [ordered]@{
        '__WIRE__' = Get-Block $texts['EtgMultiplayerMeterWire.cs'] 'public static class MeterWire'
        '__TABLE__' = Get-Block $texts['EtgMultiplayerMeterWire.cs'] 'public sealed class MeterTable'
        '__METER_FIELDS__' = $meters.Substring($start, $end - $start)
        '__PRESENTATION_STATE__' = Get-Block $presentation 'private sealed class RemotePresentation'
        '__PRESENTATION_FOR__' = Get-Block $presentation 'private RemotePresentation PresentationFor(int slot)'
        '__APPLY_PRESENTATION__' = Get-Block $presentation 'private void ApplyPresentation('
    }
    foreach ($entry in @(
        @('__NOTE_METERS__', 'private void NotePlayerMeters(int slot, byte bits)'),
        @('__TICK_METERS__', 'private void TickMeterPresentation(float dt)'),
        @('__SHADER__', 'private static int ShaderQualityValue()'),
        @('__BURN__', 'private void EmitBurningSparks(MeterSparkState state'),
        @('__RAGE__', 'private void EmitRageSparks(MeterSparkState state'),
        @('__RESET__', 'private void ResetMeterSession()')
    )) { $parts[$entry[0]] = Get-Block $meters $entry[1] }
    $parts['presentationTick'] = Get-Block $presentation 'private int TickPresentation(float dt)'
    return $parts
}

function Invoke-Case([string]$kind, $parts) {
    $source = $template
    foreach ($key in $parts.Keys) {
        if ($key -ne 'presentationTick') { $source = $source.Replace($key, $parts[$key]) }
    }
    $source = $source.Replace('__BUILD_KIND__', '"' + $kind + '"')
    $sourcePath = Join-Path $output "$kind.cs"
    $executable = Join-Path $output "$kind.exe"
    [IO.File]::WriteAllText($sourcePath, $source, [Text.UTF8Encoding]::new($false))
    $occupied = @(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' })
    if ($occupied.Count) {
        return [ordered]@{ state = 'DEFERRED'; occupied = @($occupied | Select-Object ProcessName, Id); ran = $false }
    }
    $diagnostics = & $compiler /nologo /utf8output /codepage:65001 /target:exe /langversion:5 "/out:$executable" $sourcePath 2>&1
    $compileExit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output "$kind.compile.txt"), ($diagnostics -join "`n"))
    if ($compileExit -ne 0) {
        return [ordered]@{ state = 'COMPILE_FAILED'; compileExit = $compileExit; ran = $false; diagnostics = @($diagnostics | ForEach-Object ToString) }
    }
    $lines = & $executable 2>&1
    $exitCode = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output "$kind.stdout.txt"), ($lines -join "`n"))
    $checks = @()
    foreach ($line in $lines) {
        if ($line -match '^CHECK\|(PASS|FAIL)\|([^|]+)(?:\|(.*))?$') {
            $checks += [ordered]@{ name = $matches[2]; result = $matches[1]; detail = $matches[3] }
        }
    }
    return [ordered]@{
        state = 'EXECUTED'; compileExit = $compileExit; ran = $true; exitCode = $exitCode
        compilerWarnings = @($diagnostics | Where-Object { $_ -match 'warning CS' }).Count
        passed = @($checks | Where-Object result -EQ 'PASS').Count
        failed = @($checks | Where-Object result -EQ 'FAIL').Count
        checks = $checks
    }
}

$candidate = Get-Parts ''
$baseline = Get-Parts $BaselineRevision
$negative = [ordered]@{}
foreach ($key in $candidate.Keys) { $negative[$key] = $candidate[$key] }
$gate = 'if (PresentationFor(slot).visible)'
if (-not $candidate['__TICK_METERS__'].Contains($gate)) { throw 'Negative control target gate missing' }
$negative['__TICK_METERS__'] = $candidate['__TICK_METERS__'].Replace($gate, '')
$tick = $candidate.presentationTick
$writeAt = $tick.IndexOf('state.visible = visible;', [StringComparison]::Ordinal)
$meterAt = $tick.IndexOf('TickMeterPresentation(dt);', [StringComparison]::Ordinal)
$sourceOrder = $writeAt -ge 0 -and $meterAt -gt $writeAt
$template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RageHiddenMeterRegressionHarness.cs.txt'))
[void](New-Item -ItemType Directory -Path $output)
$builds = [ordered]@{}
foreach ($case in @(
    @{ name = 'baseline'; parts = $baseline },
    @{ name = 'candidate'; parts = $candidate },
    @{ name = 'memory-negative'; parts = $negative }
)) {
    $builds[$case.name] = Invoke-Case $case.name $case.parts
    if ($builds[$case.name].state -ne 'EXECUTED') { break }
}
$expectedNames = @('apply-presentation-root-active', 'hidden-rage-suppressed', 'hidden-resume-preserves-remainder',
    'visible-other-slot-emits', 'final-visible-stealth-flag-emits', 'fire-rage-hidden-fire-only', 'shader-and-existing-cleanup')
$expectedRed = @('hidden-rage-suppressed', 'hidden-resume-preserves-remainder', 'visible-other-slot-emits', 'fire-rage-hidden-fire-only')
$expectations = [ordered]@{}
foreach ($name in @('baseline', 'candidate', 'memory-negative')) {
    $row = $builds[$name]
    $valid = $null -ne $row -and $row.state -eq 'EXECUTED'
    if ($valid) {
        $names = @($row.checks.name | Sort-Object)
        $failedNames = @($row.checks | Where-Object result -EQ 'FAIL' | ForEach-Object name | Sort-Object)
        $red = if ($name -eq 'candidate') { @() } else { $expectedRed }
        $valid = ($names -join '|') -eq (($expectedNames | Sort-Object) -join '|') `
            -and ($failedNames -join '|') -eq (($red | Sort-Object) -join '|') `
            -and $row.exitCode -eq $(if ($name -eq 'candidate') { 0 } else { 1 })
    }
    $expectations[$name] = $valid
}
$allMet = $sourceOrder -and $expectations.baseline -and $expectations.candidate -and $expectations.'memory-negative'
$result = [ordered]@{
    issue = 495; scope = 'OFFLINE_CLR_SOURCE_BOUND'; baselineRevision = $BaselineRevision
    sourceRoot = [IO.Path]::GetFullPath($SourceRoot); outputDirectory = $output
    stateVisibleBeforeMeter = $sourceOrder; builds = $builds; expectations = $expectations; allMet = $allMet
    nativeExecuted = $false; productAcceptance = $false; window = 'NOT_USED'
    limits = @(
        'Actual ApplyPresentation and meter methods execute against explicit body/options/fire/GlobalSparks ports, without game assemblies.'
        'Final presentation.visible is controlled input. Full TickPresentation, native IsVisible/Falling, visibility derivation and transport are not executed.'
        'Root stays active while the actual ApplyPresentation hides its renderer. Fire/Rage is an offline controlled combination.'
        'Rage face uses an unavailable-resource port; metal skin and scarf are fixture ports, not accepted visual behavior.'
        'Source-order check is static only. No Unity, Steam, pixels, deployment or saves are tested.'
    )
}
[IO.File]::WriteAllText((Join-Path $output 'result.json'), ($result | ConvertTo-Json -Depth 10) + "`n", [Text.UTF8Encoding]::new($false))
foreach ($name in $builds.Keys) { Write-Output "$name state=$($builds[$name].state) passed=$($builds[$name].passed) failed=$($builds[$name].failed)" }
Write-Output "RAGE_HIDDEN allMet=$allMet result=$output\result.json"
if (-not $allMet) { exit 1 }
