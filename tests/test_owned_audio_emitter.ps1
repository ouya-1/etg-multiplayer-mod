param([string]$SourceDirectory = '', [string]$OutputDirectory = '', [string]$SourceRevision = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-owned-audio-'
$result = [ordered]@{ status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision; runs = $run.Runs
    boundary = 'Actual impact playback/pool factories, kick pool factory and component; verbatim owned-pool statement from plugin OnDestroy. Unity deferred destruction and Wwise registration state are substitutes; no native Unity/Wwise, listening, GC or frame-time measurements.' }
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
    $impact = Read-Product 'EtgMultiplayerAuthoredAudioPlayerImpactRuntime.cs'
    $kick = Read-Product 'EtgMultiplayerKickableKickAudio.cs'
    $mod = Read-Product 'EtgMultiplayerMod.cs'
    $members = [Collections.Generic.List[string]]::new()
    foreach ($name in @('PlayerImpactPlayEvent', 'PlayerImpactNextEmitter', 'PlayerImpactEnsureEmitter')) {
        $members.Add((Get-Method $impact $name))
    }
    $members.Add((Get-Method $kick 'KickableKickAudioEmitter'))
    foreach ($spec in @(@($impact, '(?ms)^        private const int PlayerImpactPlaybackEmitterLimit = [^;]+;'),
        @($impact, '(?ms)^        private readonly GameObject\[\] playerImpactEmitters\r?\n            = [^;]+;'),
        @($impact, '(?m)^        private int playerImpactEmitterCursor;'),
        @($impact, '(?m)^        private bool playerImpactEmittersAttempted;'),
        @($kick, '(?m)^        private const int KickableKickAudioEmitterCount = [^;]+;'),
        @($kick, '(?ms)^        private readonly GameObject\[\] kickableKickAudioEmitters\r?\n            = [^;]+;'),
        @($kick, '(?m)^        private int kickableKickAudioEmitterCursor;'))) {
        $matches = [regex]::Matches($spec[0], $spec[1])
        if ($matches.Count -ne 1) { throw 'Product pool field extraction failed.' }
        $members.Add($matches[0].Value)
    }
    $destroy = Get-Method $mod 'OnDestroy'
    $statements = [regex]::Matches($destroy, '(?m)^            OwnedAudioEmitter\.DestroyPools\([^\r\n]+;')
    if ($statements.Count -ne 1 -and -not ($SourceRevision -and $statements.Count -eq 0)) { throw 'Plugin owned-pool cleanup statement missing.' }
    $members.Add('private void DestroyOwnedPools() {' + ($statements | ForEach-Object Value) + '}')
    $slice = Join-Path $run.Scratch 'OwnedAudioProduct.cs'
    [IO.File]::WriteAllText($slice, 'using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $exe = Join-Path $run.Scratch 'OwnedAudioEmitterTests.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        '-target:exe', ('-out:' + $exe), ('-r:' + (Join-Path $framework 'System.dll')),
        ('-r:' + (Join-Path $framework 'System.Core.dll')), $slice, (Join-Path $sourceRoot 'EtgMultiplayerOwnedAudioEmitter.cs'),
        (Join-Path $sourceRoot 'EtgMultiplayerAuthoredAudioPlayerImpactWire.cs'), (Join-Path $PSScriptRoot 'OwnedAudioEmitterTests.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Owned audio regression compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'OWNED_AUDIO_EMITTER checks=16 failures=0') { throw 'Owned audio regression failed.' }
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
