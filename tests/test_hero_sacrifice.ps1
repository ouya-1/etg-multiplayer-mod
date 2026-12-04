param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'last-owner', 'completion-kind', 'ordinary-tail')][string]$NegativeControl = 'none',
    [string]$GameAssembly = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\EtG_Data\Managed\Assembly-CSharp.dll',
    [string]$ParserDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\sync_audit\bin\Debug\net8.0',
    [string]$HarmonyDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\core'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$source = [IO.Path]::GetFullPath($SourceDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $temp) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_NOT_FRESH' }
$fixture = Join-Path $PSScriptRoot 'HeroSacrificeTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$heroPath = Join-Path $source 'EtgMultiplayerHeroSacrifice.cs'
$lifePath = Join-Path $source 'EtgMultiplayerLifecycle.cs'
$vitalsPath = Join-Path $source 'EtgMultiplayerVitals.cs'
$meterPath = Join-Path $source 'EtgMultiplayerMeterWire.cs'
$projectileWire = Join-Path $source 'EtgMultiplayerProjectileWire.cs'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
foreach ($path in @($fixture, $compiler, $heroPath, $lifePath, $vitalsPath, $meterPath, $projectileWire, $GameAssembly)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
Write-Output "HERO_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$owner = (Get-Acl -LiteralPath $output).Owner
$membersPath = Join-Path $output 'ProductMembers.cs'
$mutationPath = Join-Path $output 'ProductMutation.cs'
$executable = Join-Path $output 'HeroSacrificeTests.exe'
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$result = [ordered]@{
    sourceDirectory = $source; negativeControl = $NegativeControl; mutations = 0
    compileExit = $null; testExit = $null; checks = 0; failures = 0; members = @()
    nativeUnityExecution = $false; harmonyInstalled = $false; failure = $null; cleanup = 'NOT_RUN'
    fakeBoundaries = @('Unity/health/physics/renderer/input', 'native death/pit IEnumerator and side effects',
        'scheduler/pause/audio', 'copy datagram transport', 'statistics/restoration and other active profiles')
}
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $heroInput = $heroPath
    $lifeText = [IO.File]::ReadAllText($lifePath)
    if ($NegativeControl -ne 'none') {
        $needle = switch ($NegativeControl) {
            last-owner { 'bool eligible = lastDownSlot == 0 ? localHeroEligible' }
            completion-kind { 'packet[offset + 51] = (byte)life.revival;' }
            ordinary-tail { 'RestoreCoopPlayer(false);' }
        }
        $replacement = switch ($NegativeControl) {
            last-owner { 'bool eligible = false ? localHeroEligible' }
            completion-kind { 'packet[offset + 51] = 0;' }
            ordinary-tail { 'RestoreCoopPlayer(true);' }
        }
        $text = if ($NegativeControl -eq 'completion-kind') { $lifeText } else { [IO.File]::ReadAllText($heroPath) }
        $result.mutations = ([regex]::Matches($text, [regex]::Escape($needle))).Count
        if ($result.mutations -ne 1) { throw 'MUTATION_SHAPE' }
        if ($NegativeControl -eq 'completion-kind') { $lifeText = $text.Replace($needle, $replacement) }
        else {
            [IO.File]::WriteAllText($mutationPath, $text.Replace($needle, $replacement), [Text.UTF8Encoding]::new($false))
            $heroInput = $mutationPath
        }
    }
    $wantedLife = @('MsgCoopLife', 'CoopLifeRecordSize', 'RecoverySeconds', 'CoopDownInput', 'CoopResultsInput',
        'LifePhaseAlive', 'LifePhaseDowned', 'LifePhaseReviving', 'LifePhaseCancelled', 'LifePhaseReviveCommitted', 'LifePhaseRecovering',
        'LifeReasonNone', 'LifeReasonLethal', 'LifeReasonProgress', 'LifeReasonRescuerMoved', 'LifeReasonRescuerDamaged', 'LifeReasonRescuerLost',
        'LifeReasonCommitted', 'LifeReasonRecovered', 'LifeReasonFloorLoad', 'LifeReasonMidRunWait', 'LifeProfileNone', 'LifeProfileDowned', 'LifeProfileReviving', 'LifeProfileRecovering',
        'RescueDuration', 'CoopLife', 'coopLives', 'coopLifeRevision', 'receivedCoopLifeRevision', 'hasCoopLifeRevision',
        'GetCoopLife', 'SetLifePhase', 'LifeIsDown', 'CoopSlotConnected', 'TryCoopPosition', 'IsCoopDown', 'CoopTeamWiped', 'CoopSlotSummary',
        'ObserveCoopVitals', 'OwnsCoopPlayerDeath', 'CoopPlayerDeathPrefix', 'DownLocalPlayer', 'ApplyLocalDowning', 'ProtectCoopPlayer', 'ApplyCoopDowningNative',
        'ValidateCoopNative', 'ApplyLocalCoopRevival', 'RestoreCoopPlayer', 'CommitCoopRevival', 'BuildCoopLifePacket', 'BroadcastCoopLife', 'HandleCoopLife',
        'CoopGameOverPrefix', 'RequestCoopGameOver', 'gameOverRequested',
        'gameOverRequestFailures', 'gameOverRequests')
    $wantedVitals = @('MsgVitalsReport', 'VitalsEquipBytes', 'VitalsRecordSize', 'VitalsCoreSize', 'PlayerVitals', 'localVitals', 'playerVitals',
        'vitalsSendEquipment', 'vitalsEquipment', 'VitalsPagesPerTick', 'WriteVitalsNetworkRecord', 'ReadVitalsNetworkRecord', 'AssembleVitalsEquipment',
        'TickPlayerVitals', 'BuildVitalsReportPacket', 'WriteVitalsRecord', 'WriteVitalsCore', 'WriteVitalsCoreRecord',
        'ReadVitalsRecord', 'ReadVitalsCore', 'ReadVitalsCoreRecord', 'AcceptVitalsReport', 'AcceptPlayerVitals')
    $wantedGhost = @('GhostFormColor', 'GhostChargedColorField', 'GhostUnchargedColorField', 'GhostQueuedAnimationField',
        'ghostFormPlayer', 'ghostSavedChargedColor', 'ghostSavedUnchargedColor', 'ghostSavedFlatColor', 'ghostSavedShaderFlag', 'localGhostSpeed')
    $members = @()
    foreach ($unit in @(@{text=$lifeText; wanted=$wantedLife}, @{text=[IO.File]::ReadAllText($vitalsPath); wanted=$wantedVitals},
        @{text=[IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerGhostForm.cs')); wanted=$wantedGhost})) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($unit.text).GetRoot()
        $plugin = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' })
        if ($plugin.Count -ne 1) { throw 'PLUGIN_CLASS_SHAPE' }
        foreach ($member in $plugin[0].Members) {
            $names = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                @($member.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
            } elseif ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
                $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) { @($member.Identifier.ValueText) } else { @() }
            if (@($names | Where-Object { $unit.wanted -ccontains $_ }).Count) {
                $result.members += $names
                $members += $member.ToFullString()
            }
        }
        foreach ($name in $unit.wanted) {
            if (@($result.members | Where-Object { $_ -ceq $name }).Count -ne 1) { throw "MEMBER_SHAPE: $name" }
        }
    }
    [IO.File]::WriteAllText($membersPath, "using System;`nusing System.Collections;`nusing System.Collections.Generic;`nusing System.Reflection;`nusing System.Text;`nusing Dungeonator;`nusing HarmonyLib;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n} }", [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $HarmonyDirectory $name) -Destination $output }
    foreach ($phase in @('compile', 'test')) {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = if ($phase -eq 'compile') { $compiler } else { $executable }
        $start.UseShellExecute = $false; $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
        if ($phase -eq 'compile') {
            foreach ($argument in @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
                ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.dll')),
                ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.Core.dll')),
                ('-r:' + (Join-Path $output '0Harmony.dll')), ('-r:' + (Join-Path $output 'Mono.Cecil.dll')),
                "-out:$executable", $fixture, $heroInput, $meterPath, $projectileWire, $membersPath,
                (Join-Path $source 'EtgMultiplayerVitalsEquipmentWire.cs'))) { $start.ArgumentList.Add($argument) }
        } else { $start.ArgumentList.Add($GameAssembly) }
        $child = [Diagnostics.Process]::new(); $child.StartInfo = $start
        [void]$child.Start(); $children.Add($child)
        $stdout = $child.StandardOutput.ReadToEndAsync(); $stderr = $child.StandardError.ReadToEndAsync()
        $child.WaitForExit()
        $text = $stdout.Result + $stderr.Result
        [IO.File]::WriteAllText((Join-Path $output "$phase.log"), $text, [Text.UTF8Encoding]::new($false))
        Write-Output "$phase exit=$($child.ExitCode) terminal=EXITED waited=true drained=true"
        if ($text) { Write-Output $text.TrimEnd() }
        if ($phase -eq 'compile') {
            $result.compileExit = $child.ExitCode
            if ($child.ExitCode -ne 0) { throw 'CLR_COMPILE_FAILED' }
        } else {
            $result.testExit = $child.ExitCode
            $summary = [regex]::Match($text, 'SUMMARY checks=(\d+) failures=(\d+) nativeUnityExecution=false')
            if (-not $summary.Success) { throw 'CLR_SUMMARY_MISSING' }
            $result.checks = [int]$summary.Groups[1].Value; $result.failures = [int]$summary.Groups[2].Value
            if ($NegativeControl -eq 'none' -and ($child.ExitCode -ne 0 -or $result.failures -ne 0)) { throw 'CLR_BEHAVIOR_FAILED' }
            if ($NegativeControl -ne 'none') {
                $expected = switch ($NegativeControl) {
                    last-owner { 'FAIL last host owner starts' }
                    completion-kind { 'FAIL typed actual life codec 2' }
                    ordinary-tail { 'FAIL native tail not ordinary heal' }
                }
                if ($child.ExitCode -ne 1 -or $result.failures -eq 0 -or -not $text.Contains($expected)) { throw 'NEGATIVE_CONTROL_NOT_BEHAVIOR_FAILURE' }
            }
        }
    }
} catch {
    $result.failure = $_.Exception.Message
    throw
} finally {
    try {
        foreach ($child in $children) { if (-not $child.HasExited) { throw 'OWN_CHILD_STILL_RUNNING' } }
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $cursor = $output
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -and
            $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in @($membersPath, $mutationPath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $result.cleanup = 'DELETED_SCRATCH_LIGHT_EVIDENCE_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        foreach ($child in $children) { $child.Dispose() }
        [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($result | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    }
}
