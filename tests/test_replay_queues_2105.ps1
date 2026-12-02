#requires -Version 7.0
param([Parameter(Mandatory)][string]$GameDirectory, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root 'src'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-replay-queues-2105-'
$baseline = '2957d096'
$result = [ordered]@{ status = 'failed'; baseline = $baseline; nativeUnityExecution = $false; metrics = [ordered]@{} }
try {
    $baselineAudio = Join-Path $run.Scratch 'baseline-src'
    $null = New-Item -ItemType Directory -Path $baselineAudio
    Get-ChildItem -LiteralPath $source -Filter '*.cs' -File | Copy-Item -Destination $baselineAudio
    $audioName = 'EtgMultiplayerAuthoredAudioPlayback.cs'
    $original = git -C $root show "${baseline}:src/$audioName"
    if ($LASTEXITCODE) { throw 'Cannot read baseline playback source' }
    [IO.File]::WriteAllText((Join-Path $baselineAudio $audioName), ($original -join "`n"))
    foreach ($mode in 'baseline','candidate') {
        $shrineOutput = Join-Path ([IO.Path]::GetTempPath()) ('etgm-shrine-2105-' + $mode + '-' + [guid]::NewGuid().ToString('N'))
        $revision = if ($mode -eq 'baseline') { $baseline } else { '' }
        & (Join-Path $PSScriptRoot 'test_shrine_transactions.ps1') -Source $source -Out $shrineOutput `
            -BepInExCore (Join-Path $GameDirectory 'BepInEx/core') -SourceRevision $revision -ReplayQueues2105
        $audioOutput = Join-Path $run.Scratch ($mode + '-audio')
        $audioSource = if ($mode -eq 'baseline') { $baselineAudio } else { $source }
        & (Join-Path $PSScriptRoot 'test_authored_audio_capture.ps1') -SourceDirectory $audioSource `
            -GameDirectory $GameDirectory -OutputDirectory $audioOutput -Transport -Playback -ReplayQueues2105
        Copy-Item -LiteralPath (Join-Path $audioOutput 'run.log') -Destination (Join-Path $run.Output "$mode-audio.log")
        Copy-Item -LiteralPath (Join-Path $shrineOutput 'test.log') -Destination (Join-Path $run.Output "$mode-shrine.log")
        $result.metrics[$mode] = @(Select-String -LiteralPath (Join-Path $audioOutput 'run.log'),(Join-Path $shrineOutput 'test.log') `
            -Pattern '^REPLAY_2105 ' | ForEach-Object Line)
        if ($result.metrics[$mode].Count -ne 3) { throw "Incomplete pressure results for $mode" }
        $result.metrics[$mode] | Write-Output
    }
    $result.status = 'passed'
} catch {
    $result.error = $_.Exception.Message
    throw
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'scratch removed' }
    catch { $result.cleanup = $_.Exception.Message }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
    Write-Output "REPLAY_QUEUES_2105_EVIDENCE $($run.Output)"
}
