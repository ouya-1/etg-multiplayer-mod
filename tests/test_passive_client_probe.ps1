param([Parameter(Mandatory=$true)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Test output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Test output already exists' }
$null = New-Item -ItemType Directory -Path $output
$runner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$tokens = $null; $parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors | Out-String) }
$admission = @($ast.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.IfStatementAst] -and $_.Clauses[0].Item1.Extent.Text -eq '$PassiveClient'
})
if ($admission.Count -ne 1) { throw 'Expected one boundary admission branch' }
$admissionCode = [scriptblock]::Create($ast.ParamBlock.Extent.Text + "`n" + $admission[0].Extent.Text + @'

[pscustomobject]@{ passive=$PassiveClient; profile=$ProbeProfile; capture=$ScreenshotCapture; camera=$CameraView; clock=$ClockSource }
'@)
$roleAssignment = $ast.Find({ param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -eq '$roles'
}, $true)
$doneAssignment = $ast.Find({ param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -eq '$expectedDone'
}, $true)
$connectionBranch = $ast.Find({ param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.Clauses[0].Item1.Extent.Text -eq '$PassiveClient' -and
    $node.Extent.Text.Contains("'-etgm-passive-client'")
}, $true)
if (-not $roleAssignment -or -not $doneAssignment -or -not $connectionBranch) { throw 'Missing actual launch plan statements' }
$roleCode = [scriptblock]::Create($roleAssignment.Extent.Text)
$doneCode = [scriptblock]::Create($doneAssignment.Extent.Text)
$connectionCode = [scriptblock]::Create($connectionBranch.Extent.Text)
$cases = [Collections.Generic.List[string]]::new()

function Invoke-AdmissionCase {
    param([string]$Name, [hashtable]$Changes, [string]$ExpectedFailure = '')
    $parameters = @{ PassiveClient=$true; PrecompiledProbeDirectory='existing-bundle'; LaunchGame=$true;
        UserAuthorizedLive=$true; SaveProtectionWaived=$true }
    foreach ($parameterName in $Changes.Keys) { $parameters[$parameterName] = $Changes[$parameterName] }
    $failure = ''
    $result = $null
    try { $result = & $admissionCode @parameters } catch { $failure = $_.Exception.Message }
    if ($ExpectedFailure) {
        if (-not $failure.Contains($ExpectedFailure)) { throw ('Wrong admission result: ' + $Name + ': ' + $failure) }
    } else {
        if ($failure) { throw ('Unexpected admission failure: ' + $Name + ': ' + $failure) }
        if ($result.passive -and ($result.profile -ne 'Performance' -or $result.capture -ne 'desktop' -or
            $result.camera -ne 'native' -or $result.clock -ne 'product')) { throw ('Passive settings not applied: ' + $Name) }
    }
    $cases.Add($Name)
}

Invoke-AdmissionCase 'passive defaults' @{}
Invoke-AdmissionCase 'passive explicit observation settings' @{ ProbeProfile='Performance'; ScreenshotCapture='desktop'; CameraView='native'; ClockSource='product' }
Invoke-AdmissionCase 'legacy mode unchanged' @{ PassiveClient=$false }
foreach ($name in @('RoleCount','Combat','FloorProgression','DifferentCharacters','IsolationOnly','ReplicaNoProjectileClient','NetworkProfile','CompileOnly')) {
    $value = if ($name -eq 'RoleCount') { 2 } elseif ($name -eq 'NetworkProfile') { 'Direct' } else { $true }
    Invoke-AdmissionCase ('reject ' + $name) @{ $name = $value } 'PASSIVE_CLIENT_PARAMETER_UNSUPPORTED'
}
foreach ($name in @('PrecompiledProbeDirectory','LaunchGame','UserAuthorizedLive','SaveProtectionWaived')) {
    $value = if ($name -eq 'PrecompiledProbeDirectory') { '' } else { $false }
    Invoke-AdmissionCase ('require ' + $name) @{ $name = $value } 'PASSIVE_CLIENT_REQUIRES'
}
foreach ($change in @(@{ProbeProfile='Motion'}, @{ScreenshotCapture='window'}, @{CameraView='room'},
    @{ClockSource='probe'}, @{GraphicsThreading='single'}, @{GraphicsBackend='glcore'}, @{TimeoutSeconds=300})) {
    Invoke-AdmissionCase ('reject setting ' + @($change.Keys)[0]) $change 'PASSIVE_CLIENT_RECORDING_SETTINGS'
}

$PassiveClient = $true; $RoleCount = 2; $PassiveSeconds = 300
. $roleCode; . $doneCode
if ($roles -isnot [array] -or $roles.Count -ne 1 -or $roles[0] -cne 'B' -or $expectedDone -cne 'RECORDED passive-client') { throw 'Passive roles/completion plan differs' }
$role = $roles[0]; $argsList = @(); $IsolationOnly = $false; $RelayRoot = ''
. $connectionCode
if (($argsList -join ',') -cne '-etgm-passive-client,true,-etgm-passive-seconds,300') { throw 'Passive launch has network automation' }
$cases.Add('one B role and no autohost/connect')
$PassiveClient = $false
foreach ($RoleCount in 2..4) {
    . $roleCode; . $doneCode
    if ($roles.Count -ne $RoleCount -or $roles[0] -cne 'A' -or $expectedDone -cne 'PASS real play') { throw 'Legacy role/completion plan changed' }
}
$role = 'A'; $argsList = @(); . $connectionCode
if ($argsList.Count -ne 1 -or $argsList[0] -cne '-etgm-autohost') { throw 'Legacy host launch changed' }
$role = 'B'; $argsList = @(); $networkLinks = [ordered]@{}; . $connectionCode
if (($argsList -join ',') -cne '-etgm-connect,127.0.0.1:18177') { throw 'Legacy client launch changed' }
$cases.Add('legacy two-four roles and network plan')

$probe = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayProbe.cs'))
$passive = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayPassiveClient.cs'))
$capture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayCapture.cs'))
$runnerText = [IO.File]::ReadAllText($runner)
$staticChecks = [ordered]@{
    'source copy and compile registration' = ([regex]::Matches($runnerText, "'RealPlayPassiveClient.cs'").Count -eq 2)
    'passive awake skips fixture installation' = ($probe.IndexOf('AwakePassiveClient();') -lt $probe.IndexOf('TestDesktopGuard.Install();'))
    'passive late skips fixture dispatch' = ($probe.IndexOf('LatePassiveClient();') -lt $probe.IndexOf('ChunkStamp(0);'))
    'passive start uses shared exception dispatch' = ($probe.Contains('stack.Push(frameTimingPair ? RunFrameTimingPair() : passiveClient ? RunPassiveClient() : Run());') -and $probe.Contains('FinishPassiveClient("failure", "FAIL " + failure);'))
    'shared frame sample after table before trace' = ($probe.IndexOf('frameTimingRows++;', $probe.IndexOf('private double RecordFrameTiming')) -lt $probe.IndexOf('RealPlayRecoveryTrace.MarkLate('))
    'no scenario or gameplay driver in passive source' = ($passive -notmatch 'NewGameInternal|LoadCustomLevel|InitializeForRunWithSeed|Run\(\)|InstanceApplyFixtureHealth|TriggerInvulnerability|OnScreenAb|PerfAb|InstallProbeRoomCamera|TestDesktopGuard')
    'no frame rate or input assignment outside pair branch' = (($passive -replace '(?s)if \(frameTimingPair\)\s*\{\s*QualitySettings.vSyncCount = 0;\s*Application.targetFrameRate = pairFrameRate;\s*\}', '') -notmatch 'Application\.(targetFrameRate|runInBackground)\s*=|QualitySettings\.vSyncCount\s*=|Foyer\.DoIntroSequence\s*=')
    'actual IsClient read without role inference' = ($passive.Contains('GetProperty("IsClient", Hidden)') -and $passive.Contains('if (passiveClientState()) passiveClientFrames++;'))
    'own heartbeat and optional stop request' = ($passive.Contains('"frame-heartbeat.txt"') -and $passive.Contains('"passive-stop.txt"'))
    'menu-ready marker is not selection' = ($passive.Contains('"-passive-ready.ok"') -and -not $passive.Contains('"-selected.ok"'))
    'recorder readiness does not invent menu readiness' = ($passive.Contains('passiveRecorderReady = true;') -and -not $passive.Contains('Wait("passive native main menu"') -and $runnerText.Contains('$recording.recorderReady -ne $true'))
    'ready marker follows product window placement' = ($passive.IndexOf('Wait("passive native window placement"') -lt $passive.IndexOf('role + "-passive-ready.ok"'))
    'capture skips gameplay collectors' = ($capture.Contains('if (!lightRecording)') -and $capture.IndexOf('if (!lightRecording)') -lt $capture.IndexOf('CaptureProjectileVisuals(path);'))
    'close trace on duration and user quit' = ($passive.Contains('yield return DrainProbeCaptures();') -and $passive.Contains('private void OnApplicationQuit()') -and $passive.Contains('CloseProbeLogs();'))
    'recorded result never gameplay pass' = ($passive.Contains('"RECORDED"') -and $passive.Contains('" passive-client"') -and -not $passive.Contains('PASS real play'))
    'runner uses recording completion at both gates' = ([regex]::Matches($runnerText, '\.Trim\(\) -ne \$expectedDone').Count -eq 2)
    'runner finalization retained' = ($runnerText.Contains('Invoke-ProbeRunSafetyFinalization -Owners $owners'))
    'runner does not analyze recording as full run' = ($runnerText.Contains('if (-not $PassiveClient -and -not $FrameTimingPair) { try {') -and $runnerText.Contains("'RECORDED'"))
    'passive window helper is precompiled input' = ($runnerText.Contains("'WindowLayout\ProbeWindowNative.dll'") -and $runnerText.Contains('-PrecompiledAssemblyPath $(if ($PrecompiledProbeDirectory)'))
    'passive capture requires actual image' = ($runnerText.Contains('RECORDING_CAPTURE_IMAGE_MISSING') -and $runnerText.Contains('$captureReceipt.image'))
}
foreach ($name in $staticChecks.Keys) { if (-not $staticChecks[$name]) { throw ('Static contract failed: ' + $name) } }
$summary = [ordered]@{
    ok=$true; executedBranchCases=$cases.Count; branchCases=@($cases); staticSourceChecks=$staticChecks.Count
    compilerInvoked=$false; runnerExecuted=$false; helperExecuted=$false; gameLaunched=$false
    scope='Actual runner AST admission/role/network/completion branches; C# source contracts only, not runtime passive recording'
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
Write-Output ('PASS passive branch cases=' + $cases.Count + ' static=' + $staticChecks.Count + '; no game/runner/helper execution; result=' + (Join-Path $output 'result.json'))
