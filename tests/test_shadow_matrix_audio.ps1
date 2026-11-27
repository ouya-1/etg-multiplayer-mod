#requires -Version 7
param([Parameter(Mandatory)][string]$GameRoot)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'ShadowMatrixAudio.cs')
$disabled = [ShadowMatrixAudio]::ReadUnityDisabled((Join-Path $GameRoot 'EtG_Data\globalgamemanagers'))
$root = Join-Path (Split-Path -Parent $PSScriptRoot) ('build\matrix-audio-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $root
$marker = Join-Path $root 'wwise-muted.txt'
$cases = @(
    @($true, 1.0, 'ok', $true),       # Unity backend disabled; getter is not an output-volume contract
    @($false, 1.0, 'ok', $false),     # enabled: a successful Wwise mute cannot hide a nonzero listener
    @($false, 0.125, 'ok', $false),
    @($false, 0.0, 'ok', $true),
    @($true, 0.0, 'missing', $false), # disabled Unity cannot excuse a missing Wwise result
    @($false, 0.0, 'missing', $false),
    @($true, 0.0, 'invalid', $false)
)
foreach ($case in $cases) {
    switch ($case[2]) {
        'ok' { [IO.File]::WriteAllText($marker, 'SetOutputVolume(0, 0) = AK_Success') }
        'missing' { if ([IO.File]::Exists($marker)) { [IO.File]::Delete($marker) } }
        'invalid' { [IO.File]::WriteAllText($marker, 'not an AK_Success result') }
    }
    $ok = [ShadowMatrixAudio]::Record($root,'fixture',$PID,'synthetic',$case[0],0.75,$case[1])
    if ($ok -ne $case[3]) { throw "Wrong mute decision for: $case" }
}
$rows = [IO.File]::ReadAllLines((Join-Path $root 'mute-check.tsv'))
if ($rows.Count -ne $cases.Count -or $rows[2] -notmatch "^fixture\t$PID\tsynthetic\twwise=True\tunityDisabled=False\tlistenerBefore=0.75\tlistenerAfter=0.125\tpass=False$") {
    throw 'Missing concrete failed-instance reading in audit.'
}
try { $null=[ShadowMatrixAudio]::ReadUnityDisabled($marker); throw 'Malformed settings accepted' }
catch [System.Management.Automation.MethodInvocationException] { if ($_.Exception.InnerException -isnot [IO.InvalidDataException]) { throw } }
"MATRIX_AUDIO_OFFLINE controls=$($cases.Count) invalidSettingsRejected=true installationUnityDisabled=$disabled unityExecuted=false output=$root"
