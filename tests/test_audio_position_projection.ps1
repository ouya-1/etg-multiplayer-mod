param([string]$SourceDirectory = '', [string]$OutputDirectory = '', [string]$SourceRevision = '')
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-audio-position-'
$result = [ordered]@{ status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision; runs = $run.Runs
    boundary = 'Verbatim PlayerImpactPlayEvent and PlayKickableKickAudio methods with real event wire classes. Unity transforms, emitter pools and Wwise are boundary substitutes. Native AkGameObj.GetPosition projects world position to x/y/y; no Unity/Wwise execution, listening, transport, GC or frame-time measurements.' }
$failure = $null
function Read-Product([string]$Name) {
    if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $sourceRoot $Name)) }
    $text = (& git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/$Name") -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read product revision: $Name" }
    return $text
}
function Get-Method([string]$Text, [string]$Name) {
    $matches = [regex]::Matches($Text, '(?ms)^        private [^\r\n]+\b' + $Name + '\([^\r\n]*\)\r?\n        \{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Product method not unique: $Name" }
    return $matches[0].Value
}
try {
    $impact = Get-Method (Read-Product 'EtgMultiplayerAuthoredAudioPlayerImpactRuntime.cs') 'PlayerImpactPlayEvent'
    $kick = Get-Method (Read-Product 'EtgMultiplayerKickableKickAudio.cs') 'PlayKickableKickAudio'
    $slice = Join-Path $run.Scratch 'AudioPositionProduct.cs'
    [IO.File]::WriteAllText($slice, 'using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $impact + "`n" + $kick + '} }')
    $sources = @($slice, (Join-Path $PSScriptRoot 'AudioPositionProjectionTests.cs'))
    foreach ($name in @('EtgMultiplayerAuthoredAudioPlayerImpactWire.cs', 'EtgMultiplayerKickableKickAudioWire.cs')) {
        $path = Join-Path $run.Scratch $name
        [IO.File]::WriteAllText($path, (Read-Product $name))
        $sources += $path
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $exe = Join-Path $run.Scratch 'AudioPositionProjectionTests.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        '-target:exe', ('-out:' + $exe), ('-r:' + (Join-Path $framework 'System.dll')),
        ('-r:' + (Join-Path $framework 'System.Core.dll'))) + $sources) 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Audio position regression compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'AUDIO_POSITION_PROJECTION checks=51 failures=0') {
        throw 'Audio position regression failed.'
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
