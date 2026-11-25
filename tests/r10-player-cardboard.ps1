#requires -Version 7.0
param(
    [ValidateSet('None', 'NoCapture', 'DropOff', 'BindOff', 'RestartPhase', 'LoseOrigin', 'LocalDepthCapture', 'NoGhostDepthOffset')][string]$Mutation = 'None',
    [ValidateSet('All', 'Depth')][string]$Case = 'All',
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r10-cardboard-'
$result = [ordered]@{ status = 'blocked'; mutation = $Mutation; case = $Case; nativeUnityExecution = $false; runs = $run.Runs }
$failure = $null
try {
    $runtime = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerCardboard.cs'))
    switch ($Mutation) {
        'NoCapture' { $runtime = $runtime.Replace('plugin.cardboardSources.Add(', 'if (false) plugin.cardboardSources.Add(') }
        'DropOff' { $runtime = $runtime.Replace('source.Object == null ||', 'source.Object.transform.parent == null || source.Object == null ||') }
        'BindOff' { $runtime = $runtime.Replace('(box.Flags & PlayerCardboardWire.Attached) != 0 ? body.transform : null', 'body.transform') }
        'RestartPhase' { $runtime = $runtime.Replace('Sprite = (ushort)sprite.spriteId,', 'Sprite = 13,') }
        'LoseOrigin' { $runtime = $runtime.Replace('connection.originBinding);', '999u);') }
        'LocalDepthCapture' { $runtime = $runtime.Replace('Z = transform.position.z,', 'Z = position.z,') }
        'NoGhostDepthOffset' { $runtime = $runtime.Replace('position.z = box.Z - 0.5f;', 'position.z = box.Z;') }
    }
    $runtimePath = Join-Path $run.Scratch 'EtgMultiplayerPlayerCardboard.cs'
    [IO.File]::WriteAllText($runtimePath, $runtime)
    $sources = @((Join-Path $PSScriptRoot 'r10-player-cardboard.cs'), $runtimePath) + @(
        'EtgMultiplayerPlayerCardboardWire.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerProtocol.cs',
        'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransport.cs', 'EtgMultiplayerTransportPolicy.cs'
    ) | ForEach-Object { if ([IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path (Join-Path $project 'src') $_ } }
    $result.sourcePaths = @($sources | Where-Object { $_ -ne $runtimePath }) + (Join-Path $project 'src/EtgMultiplayerPlayerCardboard.cs')
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $core = Join-Path $GameRoot 'BepInEx/core'
    $exe = Join-Path $run.Scratch 'R10PlayerCardboard.exe'
    $arguments = @('-nologo', '-noconfig', '-langversion:5', '-target:exe', '-nowarn:0649,0414,0169',
        '-utf8output', "-out:$exe", "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
        ('-r:' + (Join-Path $core '0Harmony.dll'))) + $sources
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Cardboard fixture compilation failed; this is not an accepted negative control.' }
    foreach ($dependency in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $run.Scratch
    }
    $test = Invoke-OfflineFixtureProcess $run $exe @($Case) 'test'
    Write-Output ($test.Text -split "`r?`n" | Where-Object { $_ -match '^(FAIL |R10_PLAYER_CARDBOARD |CARDBOARD_DEPTH )' })
    if ($test.Text -notmatch 'R10_PLAYER_CARDBOARD checks=(\d+) failures=(\d+)') { Write-Output $test.Text; throw 'Cardboard runtime summary missing.' }
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    if ($Mutation -eq 'None') {
        if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'Normal cardboard runtime failed.' }
        $result.status = 'passed'
    } else {
        if ($test.ExitCode -ne 1 -or $result.failures -eq 0) { throw 'Cardboard negative control did not produce a runtime assertion failure.' }
        $target = switch ($Mutation) {
            'NoCapture' { 'FAIL captured actual attachment count' }
            'DropOff' { 'FAIL inactive item keeps same real box and off blank frame' }
            'BindOff' { 'FAIL off keeps true blank sprite without inventing hidden state' }
            'RestartPhase' { 'FAIL actual on nonzero animation phase captured' }
            'LoseOrigin' { 'FAIL actual envelope codec preserves source binding, floor and session' }
            'LocalDepthCapture' { 'FAIL actual source worldZ captures native child-parent depth' }
            'NoGhostDepthOffset' { 'FAIL evaluated box worldZ follows source physical depth with existing ghost offset' }
        }
        if (-not $test.Text.Contains($target)) { throw 'Negative control missed its target behavior.' }
        $result.status = 'negative-control-rejected'
    }
} catch {
    $failure = $_; $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupError = $_.Exception.Message; if (!$failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
