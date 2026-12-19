param(
    [string]$SourceDirectory = '',
    [Parameter(Mandatory)][string]$NativeSource,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$NativeSource = (Resolve-Path -LiteralPath $NativeSource).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) { throw 'FRESH_TEMP_OUTPUT_REQUIRED' }
$ancestor = $tempRoot
while ($ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_OUTPUT_ANCESTOR' }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
$checks = 0
function Check([bool]$ok, [string]$name) {
    if (-not $ok) { throw ('FAIL ' + $name) }
    $script:checks++
}
function Block([string]$text, [string]$marker) {
    $at = $text.IndexOf($marker, [StringComparison]::Ordinal)
    if ($at -lt 0) { return $null }
    if ($text.IndexOf($marker, $at + $marker.Length, [StringComparison]::Ordinal) -ge 0) { return $null }
    $open = $text.IndexOf([char]123, $at)
    if ($open -lt 0) { return $null }
    $depth = 0
    for ($index = $open; $index -lt $text.Length; $index++) {
        if ($text[$index] -eq [char]123) { $depth++ }
        elseif ($text[$index] -eq [char]125) {
            $depth--
            if ($depth -eq 0) { return $text.Substring($at, $index - $at + 1) }
        }
    }
    return $null
}
function Ordered([string]$text, [string[]]$parts, [string]$name) {
    $cursor = 0
    foreach ($part in $parts) {
        $at = $text.IndexOf($part, $cursor, [StringComparison]::Ordinal)
        if ($at -lt 0) { Check $false ($name + ': missing/ordered ' + $part); return }
        $cursor = $at + $part.Length
    }
    Check $true $name
}

function Read-ProductFile([string]$name) {
    $files = @(Get-ChildItem -LiteralPath $SourceDirectory -Recurse -File -Filter $name |
        Where-Object { $_.Name -ceq $name })
    if ($files.Count -ne 1) { throw "Expected exactly one product source: $name ($($files.Count) found)" }
    [IO.File]::ReadAllText($files[0].FullName)
}
$capture = Read-ProductFile 'EtgMultiplayerAuthoredAudioCapture.cs'
$enemy = Read-ProductFile 'EtgMultiplayerEnemyScriptAudio.cs'
$transport = Read-ProductFile 'EtgMultiplayerAuthoredAudioTransport.cs'
$playback = Read-ProductFile 'EtgMultiplayerAuthoredAudioPlayback.cs'
$freeze = [IO.File]::ReadAllText((Join-Path $NativeSource 'GameActorFreezeEffect.cs'))

$closure = Block $freeze 'effectData.OnActorPreDeath = delegate(Vector2 dir)'
Check ($closure -ne $null) 'native freeze closure missing'
Ordered $closure @(
    'if (actor.IsFrozen)',
    'DestroyCrystals(effectData, !actor.IsFalling);',
    'AkSoundEngine.PostEvent("Play_OBJ_crystal_shatter_01", GameManager.Instance.PrimaryPlayer.gameObject);'
) 'native closure has one named event after crystal destruction'
$post = $closure.IndexOf('AkSoundEngine.PostEvent("Play_OBJ_crystal_shatter_01"', [StringComparison]::Ordinal)
$destroy = $closure.IndexOf('UnityEngine.Object.Destroy(actor.gameObject)', $post, [StringComparison]::Ordinal)
Check ($post -ge 0 -and $destroy -gt $post) 'native non-signature destroy follows the event'

Check (-not $enemy.Contains('GameActorFreezeEffect')) 'freeze closure is not captured by EnemyScriptAudio'
Check ($enemy.Contains('AIActor direct = EnemyScriptAudioComponent(emitter);')) 'emitter host lookup changed unexpectedly'
Check ($capture.Contains('private bool AuthoredAudioObservationCurrent(AuthoredAudioObservation observation)')) 'capture current gate missing'
Check ($capture.Contains('AuthoredAudioEnemyOwnerCurrent(observation.owner, observation.source, observation.site)')) 'capture still requires a live source'
Check ($capture.Contains('private AuthoredAudioObservation[] CopyAuthoredAudioEnemyObservations()')) 'capture copy gate missing'
Check ($capture.Contains('AuthoredAudioEnemyOwnerCurrent(copy[i].owner, copy[i].source, copy[i].site)')) 'copy still rejects the destroyed source'
Check ($capture.Contains('owner.actor.healthHaver.IsDead')) 'death fallback still reads the destroyed actor'
Check (-not $capture.Contains('terminalAtCapture')) 'uncommitted terminal snapshot is present'

Check ($transport.Contains('ended = !AuthoredAudioEnemyOwnerCurrent(tracked.owner, tracked.owner.actor, 3)')) 'lifecycle owner end missing'
Check ($transport.Contains('frame.Kind = ended ? AuthoredAudioDeliveryWire.End : AuthoredAudioDeliveryWire.Position;')) 'lifecycle End selection missing'
Ordered $playback @(
    'if (frame.Kind == AuthoredAudioDeliveryWire.End)',
    'QueueAuthoredAudioPlaybackCleanup(frame.EmitterLease, emitter);'
) 'End queues playback cleanup'
$cleanup = Block $playback 'private void DrainAuthoredAudioPlaybackCleanup()'
Check ($cleanup -ne $null) 'playback cleanup missing'
Ordered $cleanup @(
    'if (emitter.registered && emitter.postAttempted && !emitter.stopped)',
    'AkSoundEngine.StopAll(emitter.gameObject);',
    'if (AkSoundEngine.UnregisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)',
    'UnityEngine.Object.Destroy(emitter.gameObject);'
) 'End cleanup stops the posted one-shot before object retirement'
Check ($playback.Contains('DrainAuthoredAudioPlaybackCleanup();')) 'cleanup is not drained by playback tick'

$result = [ordered]@{
    issue = 539
    status = 'BLOCKED'
    checks = $checks
    sourceDirectory = $SourceDirectory
    nativeSourceDirectory = $NativeSource
    nativeUnityExecution = $false
    behaviorTested = $false
    compilerInvoked = $false
    windowUsed = $false
    findings = @(
        'The native freeze closure posts one named event after its crystal destruction and before non-signature actor destruction.',
        'EnemyScriptAudio cannot attribute the PrimaryPlayer emitter to the frozen actor.',
        'Capture and copy reject the event after the actor is destroyed.',
        'Lifecycle emits End, and playback cleanup calls StopAll on its owned emitter before retiring it; actual sound duration and audible truncation remain unverified.'
    )
    scope = 'Static source contract only; no runtime, CLR, Wwise or listening result.'
}
$text = $result | ConvertTo-Json -Depth 4
New-Item -ItemType Directory -Path $output | Out-Null
[IO.File]::WriteAllText((Join-Path $output 'result.json'), $text, [Text.UTF8Encoding]::new($false))
Write-Output $text
exit 1
