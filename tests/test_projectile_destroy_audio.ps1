param(
    [string]$SourceDirectory = '',
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r10-audio-clr-'
$project = Split-Path -Parent $PSScriptRoot
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$decompiled = Join-Path $GameRoot 'multiplayer_mod/decompiled/Projectile.cs'
$result = [ordered]@{
    status = 'blocked'; sourceDirectory = $SourceDirectory; nativeSource = $decompiled
    nativeUnityExecution = $false; actualProductSource = $true; modeledNativeBoundary = $true
    sharedRouterIntegrated = $false; variants = @(); runs = $run.Runs
}
$failure = $null

function Get-SourceBlock([string]$Text, [string]$Anchor) {
    $start = $Text.IndexOf($Anchor, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Text.IndexOf($Anchor, $start + $Anchor.Length, [StringComparison]::Ordinal) -ge 0) {
        throw "Source block anchor is missing or ambiguous: $Anchor"
    }
    $open = $Text.IndexOf('{', $start)
    $depth = 0
    for ($offset = $open; $offset -lt $Text.Length; $offset++) {
        if ($Text[$offset] -eq '{') { $depth++ }
        if ($Text[$offset] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($start, $offset - $start + 1) }
        }
    }
    throw "Unterminated source block: $Anchor"
}

function Replace-Once([string]$Text, [string]$Old, [string]$New) {
    if ([regex]::Matches($Text, [regex]::Escape($Old)).Count -ne 1) { throw "Mutation anchor: $Old" }
    return $Text.Replace($Old, $New)
}

try {
    $native = Get-SourceBlock ([IO.File]::ReadAllText($decompiled)) 'protected virtual void HandleDestruction('
    $destruction = Get-SourceBlock $native 'if (this.OnDestruction != null)'
    $despawn = Get-SourceBlock $native 'if (!SpawnManager.Despawn(base.gameObject, m_spawnPool))'
    $audio = Get-SourceBlock $native 'if (GameManager.AUDIO_ENABLED && !string.IsNullOrEmpty(onDestroyEventName))'
    $nativeSlice = @"
using System;
using UnityEngine;
public class Projectile : MonoBehaviour
{
    public Action<Projectile> OnDestruction;
    public object Owner;
    public string onDestroyEventName;
    private object m_spawnPool;
    public int nativeDestroyCalls;
    public void NativeDestroy() { nativeDestroyCalls++; HandleDestruction(); }
    protected virtual void HandleDestruction()
    {
        $destruction
        $despawn
        $audio
    }
}
"@
    $nativePath = Join-Path $run.Scratch 'NativeProjectileSlice.cs'
    [IO.File]::WriteAllText($nativePath, $nativeSlice)
    $capturePath = Join-Path $SourceDirectory 'EtgMultiplayerProjectileDestroyAudioCapture.cs'
    $runtimePath = Join-Path $SourceDirectory 'EtgMultiplayerProjectileDestroyAudio.cs'
    $capture = [IO.File]::ReadAllText($capturePath)
    $runtime = [IO.File]::ReadAllText($runtimePath)
    $harness = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ProjectileDestroyAudioTests.cs'))
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $core = Join-Path $GameRoot 'BepInEx/core'
    foreach ($variant in @('normal', 'original-native-no-hook', 'missing-capture', 'wrong-sound', 'duplicate', 'fake-terminal', 'retained-emitter-reference', 'invalid-host-post')) {
        $variantCapture = $capture
        $variantRuntime = $runtime
        $variantHarness = $harness
        switch ($variant) {
            'original-native-no-hook' {
                $variantHarness = Replace-Once $harness 'new EtgMultiplayerPlugin(true).FixtureInstall(new Harmony("etgm.r10.projectile-destroy-audio.tests"));' ''
            }
            'missing-capture' {
                $variantCapture = Replace-Once $capture 'if (instruction.Calls(post))' 'if (false && instruction.Calls(post))'
            }
            'wrong-sound' {
                $variantRuntime = Replace-Once $runtime 'AkSoundEngine.PostEvent(ProjectileDestroyAudioWire.EventName, emitter,' 'AkSoundEngine.PostEvent("Play_WPN_wandbundle_shot_01", emitter,'
            }
            'duplicate' {
                $variantRuntime = Replace-Once $runtime 'if (!projectileDestroyAudioSeen.Add(id))' 'if (false && !projectileDestroyAudioSeen.Add(id))'
            }
            'fake-terminal' {
                $fake = 'plugin.BroadcastWorldPacket(ProjectileDestroyAudioWire.Build(id, projectile.transform.position.x, projectile.transform.position.y, projectile.transform.position.z, ProtocolRevision));' + "`n            return new ProjectileDestroyAudioCapture {"
                $variantCapture = Replace-Once $capture 'return new ProjectileDestroyAudioCapture {' $fake
            }
            'retained-emitter-reference' {
                $variantRuntime = Replace-Once $runtime 'activeEmitters.Remove(gameObject);' 'activeEmitters.Contains(gameObject);'
            }
            'invalid-host-post' {
                $variantCapture = Replace-Once $capture 'if (playingId == 0) return playingId;' ''
            }
        }
        $variantDirectory = Join-Path $run.Scratch $variant
        $null = New-Item -ItemType Directory -Path $variantDirectory
        $variantCapturePath = Join-Path $variantDirectory 'Capture.cs'
        $variantRuntimePath = Join-Path $variantDirectory 'Replay.cs'
        $variantHarnessPath = Join-Path $variantDirectory 'Tests.cs'
        [IO.File]::WriteAllText($variantCapturePath, $variantCapture)
        [IO.File]::WriteAllText($variantRuntimePath, $variantRuntime)
        [IO.File]::WriteAllText($variantHarnessPath, $variantHarness)
        $exe = Join-Path $variantDirectory 'ProjectileDestroyAudioTests.exe'
        $compileArguments = @('-nologo', '-noconfig', '-utf8output', '-langversion:5', '-target:exe', "-out:$exe",
            "-r:$framework/System.dll", "-r:$framework/System.Core.dll", ('-r:' + (Join-Path $core '0Harmony.dll')),
            $variantCapturePath, $variantRuntimePath, $variantHarnessPath, $nativePath,
            (Join-Path $SourceDirectory 'EtgMultiplayerProjectileDestroyAudioWire.cs'),
            (Join-Path $SourceDirectory 'EtgMultiplayerOwnedAudioEmitter.cs'),
            (Join-Path $SourceDirectory 'EtgMultiplayerReliableStream.cs'),
            (Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs'))
        $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $compileArguments ($variant + '-compile')
        if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw "Variant did not compile: $variant" }
        $test = Invoke-OfflineFixtureProcess $run $exe @($core) ($variant + '-run')
        if ($test.Text -notmatch 'PROJECTILE_DESTROY_AUDIO checks=(\d+) failures=(\d+)') {
            Write-Output $test.Text
            throw "Variant has no behavioral summary: $variant"
        }
        $checks = [int]$Matches[1]
        $failures = [int]$Matches[2]
        $accepted = if ($variant -eq 'normal') { $test.ExitCode -eq 0 -and $failures -eq 0 } else {
            $test.ExitCode -eq 1 -and $failures -gt 0 -and $test.Text -notmatch 'HARNESS_ERROR|TypeLoadException|MissingMethodException'
        }
        if ($variant -eq 'invalid-host-post' -and
            -not $test.Text.Contains('FAIL host-invalid-playing-id-has-no-fact-and-reborrow-can-post ASSERT failed host Post publishes zero packets and no capture')) {
            $accepted = $false
        }
        $result.variants += [ordered]@{ name = $variant; compileExit = $compile.ExitCode; runExit = $test.ExitCode
            checks = $checks; failures = $failures; expectedOutcome = $accepted }
        Write-Output "PROJECTILE_DESTROY_AUDIO_VARIANT $variant checks=$checks failures=$failures expected=$accepted"
        if (!$accepted) { Write-Output $test.Text; throw "Unexpected behavioral outcome: $variant" }
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupError = $_.Exception.Message; if (!$failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
