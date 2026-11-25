param([string]$SourceDirectory = '', [string]$OutputDirectory = '', [string]$SourceRevision = '')
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-rage-face-retirement-'
$result = [ordered]@{ issue = 1648; relatedIssue = 519; status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision; runs = $run.Runs
    boundary = 'Verbatim TickMeterPresentation, DespawnRageFace, ResetMeterSession, NotePlayerMeters and MeterSparkState with real MeterTable. VFX factory, sprites, particles, native animation and Unity objects are substitutes. No Unity, transport, pixel or actual received-damage timing evidence; existing periodic rage-bit reconstruction remains unchanged.' }
$failure = $null
function Read-Product([string]$Name) {
    if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $sourceRoot $Name)) }
    $text = (& git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/$Name") -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read product revision: $Name" }
    return $text
}
try {
    $source = Read-Product 'EtgMultiplayerMeters.cs'
    $members = [Collections.Generic.List[string]]::new()
    foreach ($name in @('MeterSparkState', 'TickMeterPresentation', 'DespawnRageFace', 'ResetMeterSession', 'NotePlayerMeters')) {
        $matches = [regex]::Matches($source, '(?ms)^        private [^\r\n]+\b' + $name + '(?:\([^\r\n]*\))?\r?\n        \{.*?^        \}')
        if ($matches.Count -ne 1) { throw "Product member not unique: $name" }
        $members.Add($matches[0].Value)
    }
    $slice = Join-Path $run.Scratch 'RageFaceProduct.cs'
    [IO.File]::WriteAllText($slice, 'using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }')
    $wire = Join-Path $run.Scratch 'EtgMultiplayerMeterWire.cs'
    [IO.File]::WriteAllText($wire, (Read-Product 'EtgMultiplayerMeterWire.cs'))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $exe = Join-Path $run.Scratch 'RageFaceRetirementTests.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        '-target:exe', ('-out:' + $exe), ('-r:' + (Join-Path $framework 'System.dll')),
        ('-r:' + (Join-Path $framework 'System.Core.dll')), $slice, $wire, (Join-Path $PSScriptRoot 'RageFaceRetirementTests.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Rage face retirement compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'RAGE_FACE_RETIREMENT checks=19 failures=0') {
        throw 'Rage face retirement regression failed.'
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
