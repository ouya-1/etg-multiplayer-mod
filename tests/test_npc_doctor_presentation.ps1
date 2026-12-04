param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [ValidateSet('presentation', 'reconnect', 'economy')][string]$Case = 'presentation',
    [ValidateSet('None', 'Capture', 'LocalPriority', 'Fairy', 'NativeSideEffect', 'Reconnect')][string]$Mutation = 'None',
    [string]$SourceRevision = '',
    [string]$OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('etgm-npc-doctor-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile' }
if (($Mutation -eq 'Reconnect' -and $Case -ne 'reconnect') -or
    ($Case -eq 'reconnect' -and $Mutation -notin @('None', 'Reconnect')) -or
    ($Case -eq 'economy' -and $Mutation -ne 'None')) { throw 'MUTATION_CASE_MISMATCH' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or
    -not [IO.Path]::GetFileName($output).StartsWith('etgm-npc-doctor-', [StringComparison]::Ordinal)) {
    throw 'OUTPUT_MUST_BE_NEW_NAMED_TEMP_CHILD'
}
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_PATH: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
function Extract([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Text.IndexOf($Signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "MEMBER_NOT_UNIQUE: $Signature"
    }
    $brace = $Text.IndexOf('{', $start)
    $depth = 1
    for ($finish = $brace + 1; $finish -lt $Text.Length -and $depth -gt 0; $finish++) {
        if ($Text[$finish] -eq '{') { $depth++ }
        if ($Text[$finish] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "MEMBER_UNBALANCED: $Signature" }
    return $Text.Substring($start, $finish - $start)
}
Assert-NoReparse $output
$presentation = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerNpcDoctorPresentation.cs'))
$wire = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerNpcDoctorWire.cs'))
if ($SourceRevision) {
    $presentation = & git -C $project show ($SourceRevision + ':src/EtgMultiplayerNpcDoctorPresentation.cs')
    if ($LASTEXITCODE -ne 0) { throw 'PRESENTATION_SOURCE_REVISION_MISSING' }
    $presentation = $presentation -join "`n"
    $wire = & git -C $project show ($SourceRevision + ':src/EtgMultiplayerNpcDoctorWire.cs')
    if ($LASTEXITCODE -ne 0) { throw 'WIRE_SOURCE_REVISION_MISSING' }
    $wire = $wire -join "`n"
}
$floors = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerFloors.cs'))
$session = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerSession.cs'))
$world = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerWorld.cs'))
$slotBranch = Extract $session 'if (type == MsgSlotAssign)'
$readyBranch = Extract $floors 'if (lastFollowedFloor == currentFloorDescriptor.generation)'
$routing = 'using System; using UnityEngine; using PeerHandle = System.Int32; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    'private void AcceptDoctorFixtureSeat(byte[] data) { byte type = data[4];' + $slotBranch + '}' +
    'private void TickDoctorFixtureReady(float dt) {' + $readyBranch + '}' +
    (Extract $floors 'private bool ExplicitFloorRecoveryReady(') +
    (Extract $floors 'private void HandleFloorReady(') +
    'private void DoctorFixtureUplink(byte[] packet, PeerHandle source) { Peer connection;' +
    (Extract $world 'if (!hosting || !peers.TryGetValue(source, out connection) || connection.assignedSlot <= 0)') +
    (Extract $world 'if (connection.recoveryRequired && packet[4] != MsgEnemyRequest)') +
    (Extract $world 'if (packet[4] != MsgEnemyRequest && !recoveryReadiness.AllowGameplayRequest())') +
    'if (packet[4] == NpcDoctorWire.Message) HandleDoctorUplink(packet, connection);' + '}}}'
$nativeTent = [IO.File]::ReadAllText((Join-Path $decompiled 'SmashTentController.cs'))
$nativeTent = $nativeTent.Replace('private void HandleSmashEvent(',
    '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] private void HandleSmashEvent(')
$actor = [IO.File]::ReadAllText((Join-Path $decompiled 'GameActor.cs'))
$nativeActor = 'using System; using System.Collections; using UnityEngine; public partial class GameActor {' +
    (Extract $actor 'public GameObject PlayFairyEffectOnActor(') +
    (Extract $actor 'protected IEnumerator HandleFairyFlyEffect(') + '}'
$expected = $null
switch ($Mutation) {
    Capture {
        $before = 'plugin.doctorLocalShow = show;'
        $after = 'plugin.doctorLocalShow = null;'
        $expected = 'FAIL native show emits doctor frame'
    }
    LocalPriority {
        $before = 'if (local || !sameRoom) ReleaseDoctorMask(tent);'
        $after = 'local = false; if (!sameRoom) ReleaseDoctorMask(tent);'
        $expected = 'FAIL local service takes doctor display priority while remote fairy continues'
    }
    Fairy {
        $before = 'plugin.doctorLocalShow.Fairy = spawned.GetComponent<tk2dBaseSprite>();'
        $after = 'plugin.doctorLocalShow.Fairy = null;'
        $expected = 'FAIL frame captures bottle hide smash and native fairy'
    }
    NativeSideEffect {
        $before = 'show.Validated = true;'
        $after = 'show.Tent.Source.DrGreet.TalkingPlayer = GameManager.Instance.PrimaryPlayer; show.Tent.Source.DoSmash(); show.Validated = true;'
        $expected = 'FAIL observer causes no native healing bottle consumption FSM or input changes'
    }
    Reconnect {
        $before = 'RepublishLocalDoctorPresentation();'
        $after = ';'
        $expected = 'FAIL same-process ready branch republishes retained doctor terminal exactly once'
    }
}
if ($Mutation -ne 'None') {
    if ($Mutation -eq 'Reconnect') {
        if (-not $routing.Contains($before)) { throw 'MUTATION_TARGET_MISSING' }
        $routing = $routing.Replace($before, $after)
    } else {
        if (-not $presentation.Contains($before)) { throw 'MUTATION_TARGET_MISSING' }
        $presentation = $presentation.Replace($before, $after)
    }
}
$scratchNames = @('Presentation.cs', 'Wire.cs', 'SmashTentController.cs', 'Fairy.cs', 'Routing.cs', 'RecoveryScenes.cs',
    'NpcDoctorPresentationTests.cs', 'NpcDoctorReconnectTests.cs', 'NpcDoctorEconomyTests.cs',
    'NpcDoctorPresentationTests.exe', '0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$processes = [Collections.Generic.List[System.Diagnostics.Process]]::new()
$report = [ordered]@{
    issue = $(if ($Case -eq 'economy') { 1593 } else { 1100 })
    status = 'NOT_RUN'; sourceDirectory = $project; case = $Case; mutation = $Mutation
    sourceRevision = $SourceRevision
    outputDirectory = $output; compileExit = $null; testExit = $null; checks = $null; failures = $null; errors = $null
    mutationDetected = $false; cleanup = 'NOT_RUN'; nativeUnity = $false; nativeGame = $false
    boundaries = @(
        'Complete current doctor presentation and wire source execute with real Harmony, against complete extracted native SmashTentController and GameActor fairy methods.'
        'Native HandleSmash, HandleSmashEvent, HandleHearts and fairy motion run in a controlled coroutine scheduler. Native animation event delivery is simulated; AIAnimator duration, actor movement, health/UI and Unity object lifecycle are substitutes.'
        'Receiver uses product sprite-only creation, masks, native interaction association priority, concurrent remote selection, terminal idle, bottle fragments, interruption, ready replay and cleanup. Silence is never completion. No observer DoSmash or health effect is authorized.'
        'Audio PostEvent is counted by a substitute. The named bottle asset event and lack of existing authored-audio admission are static evidence, not audible playback evidence. First-frame publication is exercised; first-frame rendered visibility is not guaranteed by this model.'
        'Networking, floor envelope/readiness, actual NPC asset/FSM execution, rendering, sprite collection mapping and collision engine are not executed. Public routing integration requires separate static review and full compilation.'
        'Reconnect case executes the verbatim SlotAssign branch, current-floor ready branch with actual ExplicitFloorRecoveryReady, and complete host HandleFloorReady. Complete packet/host admission, native readiness/layout, transport delivery and other routing collaborators are substitutes; the entire HandlePacket/TickExplicitFloor dispatchers are not executed.'
        'Reconnect reverse-order delivery executes the three actual host gameplay admission if-blocks and real HandleDoctorUplink with loadedFloor still zero. Host global readiness is a ready/not-ready input; the envelope codec and transport lanes are static-review boundaries, not executed networking.'
        'Reconnect case drives native completion while transport is disconnected, then actual seat/ready branches and doctor uplink. Default presentation case retains the original suite; no automatic negative-control batch.'
        'Mutations require compile0/test1/errors0 plus named assertion. Exceptions do not count as successful regression detection.'
        'No game process, deployment, hashes, WINDOW pairing or measured performance benefit.'
        'Economy case executes the real wire codec and multiple-patient departure/clear consumers. Cecil assertions only confirm absence of the three removed temporary allocations, not GC or frame-time improvement.'
    )
}
$failure = $null
Write-Output "NPC_DOCTOR_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    . (Join-Path $PSScriptRoot 'RecoveryScenesFixture.ps1')
    [IO.File]::WriteAllText((Join-Path $output 'RecoveryScenes.cs'), (Read-RecoveryScenesFixture $project -NeedsSceneType))
    [IO.File]::WriteAllText((Join-Path $output 'Presentation.cs'), $presentation)
    [IO.File]::WriteAllText((Join-Path $output 'Wire.cs'), $wire)
    [IO.File]::WriteAllText((Join-Path $output 'SmashTentController.cs'), $nativeTent)
    [IO.File]::WriteAllText((Join-Path $output 'Fairy.cs'), $nativeActor)
    [IO.File]::WriteAllText((Join-Path $output 'Routing.cs'), $routing)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcDoctorPresentationTests.cs') -Destination $output
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcDoctorReconnectTests.cs') -Destination $output
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcDoctorEconomyTests.cs') -Destination $output
    foreach ($library in $scratchNames | Where-Object { $_.EndsWith('.dll') }) {
        Copy-Item -LiteralPath (Join-Path $game ('BepInEx/core/' + $library)) -Destination $output
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $output 'NpcDoctorPresentationTests.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', ('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')),
        ('/r:"{0}"' -f (Join-Path $output 'Mono.Cecil.dll')), ('/out:"{0}"' -f $exe)) +
        @($scratchNames | Where-Object { $_.EndsWith('.cs') } | ForEach-Object { '"{0}"' -f (Join-Path $output $_) })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $output -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $processes.Add($compile); $report.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) { throw 'NPC_DOCTOR_COMPILE_FAILED' }
    $test = Start-Process -FilePath $exe -ArgumentList $Case -WorkingDirectory $output -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $output 'run.log') -RedirectStandardError (Join-Path $output 'run.err.log')
    $processes.Add($test); $report.testExit = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $output 'run.log'))
    Write-Output $log
    $summary = [regex]::Match($log, '(?m)^NPC-DOCTOR checks=(\d+) failures=(\d+) errors=(\d+)\r?$')
    if (-not $summary.Success) { throw 'NPC_DOCTOR_SUMMARY_MISSING' }
    $report.checks = [int]$summary.Groups[1].Value
    $report.failures = [int]$summary.Groups[2].Value
    $report.errors = [int]$summary.Groups[3].Value
    if ($report.checks -eq 0) { throw 'NPC_DOCTOR_NO_CHECKS' }
    $report.status = if ($report.errors -gt 0) { 'ERROR' }
        elseif ($test.ExitCode -eq 0 -and $report.failures -eq 0) { 'PASS_SCOPED' } else { 'FAIL' }
    if ($Mutation -ne 'None') {
        $report.mutationDetected = $test.ExitCode -eq 1 -and $report.errors -eq 0 -and $report.failures -gt 0 -and $log.Contains($expected)
        if (-not $report.mutationDetected -and $report.errors -eq 0) { $report.status = 'MUTATION_NOT_DETECTED' }
    }
} catch {
    $failure = $_; $report.status = 'ERROR'; $report.error = $_.Exception.Message
} finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ne $tempRoot) { throw 'OUTPUT_OUTSIDE_TEMP' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        foreach ($process in $processes) { if (-not $process.HasExited) { throw 'OWNED_PROCESS_RUNNING' } }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($leaf in $scratchNames) {
            $target = [IO.Path]::GetFullPath((Join-Path $output $leaf))
            if ([IO.Path]::GetDirectoryName($target) -ne $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $target) {
                Assert-NoReparse $target
                if ((Get-Item -LiteralPath $target -Force).PSIsContainer) { throw 'SCRATCH_IS_DIRECTORY' }
                if ((Get-Acl -LiteralPath $target).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
        }
        foreach ($leaf in $scratchNames) {
            $target = Join-Path $output $leaf
            if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Force }
        }
        $report.cleanup = 'GENERATED_INPUTS_AND_BINARIES_REMOVED_LOGS_RETAINED'
    } catch { $report.cleanup = 'BLOCKED'; $report.cleanupError = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_DOCTOR_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($Mutation -ne 'None' -and $report.mutationDetected) { exit 0 }
if ($report.status -ne 'PASS_SCOPED') { exit 1 }
