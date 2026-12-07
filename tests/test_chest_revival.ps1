param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'target-tie', 'byte51-drop', 'restore-true', 'glitch-suppress')][string]$NegativeControl = 'none',
    [string]$GameAssembly = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\EtG_Data\Managed\Assembly-CSharp.dll',
    [string]$ParserDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\sync_audit\bin\Debug\net8.0',
    [string]$HarmonyDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\core'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$source = [IO.Path]::GetFullPath($SourceDirectory).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output).TrimEnd('\') -ne $temp) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_NOT_FRESH' }
$fixture = Join-Path $PSScriptRoot 'ChestRevivalTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$chestPath = Join-Path $source 'EtgMultiplayerChestRevival.cs'
$lifePath = Join-Path $source 'EtgMultiplayerLifecycle.cs'
$vitalsPath = Join-Path $source 'EtgMultiplayerVitals.cs'
$environmentPath = Join-Path $source 'EtgMultiplayerEnvironment.cs'
$protocolPath = Join-Path $source 'EtgMultiplayerProtocol.cs'
$reliablePath = Join-Path $source 'EtgMultiplayerReliableStream.cs'
$heroPath = Join-Path $source 'EtgMultiplayerHeroSacrifice.cs'
$identityPath = Join-Path $source 'EtgMultiplayerIdentity.cs'
$sessionPath = Join-Path $source 'EtgMultiplayerSession.cs'
$modPath = Join-Path $source 'EtgMultiplayerMod.cs'
$dragunPath = Join-Path $source 'EtgMultiplayerDragunBridge.cs'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
foreach ($path in @($fixture, $compiler, $chestPath, $lifePath, $vitalsPath, $environmentPath,
    $protocolPath, $reliablePath, $heroPath, $identityPath, $sessionPath, $modPath, $dragunPath, $GameAssembly)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $ParserDirectory $name) -PathType Leaf)) {
        throw "ROS_SYNTAX_MISSING: $name"
    }
}
foreach ($name in $dependencies) {
    if (-not (Test-Path -LiteralPath (Join-Path $HarmonyDirectory $name) -PathType Leaf)) {
        throw "HARMONY_DEPENDENCY_MISSING: $name"
    }
}
Write-Output "CHEST_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$owner = (Get-Acl -LiteralPath $output).Owner
$membersPath = Join-Path $output 'ProductMembers.cs'
$mutationPath = Join-Path $output 'ChestRevivalMutation.cs'
$executable = Join-Path $output 'ChestRevivalTests.exe'
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$result = [ordered]@{
    sourceDirectory = $source
    outputDirectory = $output
    negativeControl = $NegativeControl
    mutations = 0
    compileExit = $null
    testExit = $null
    checks = 0
    failures = 0
    members = @()
    nativeUnityExecution = $false
    harmonyInstalled = $false
    gameAssemblyLoaded = $false
    staticExecution = @('ClearEnvironmentState source-bound only')
    fakeBoundaries = @(
        'Unity/GameManager/PlayerController/Chest native coroutine and visual bodies',
        'transport, scene registry, audio, input, and unrelated feature hooks',
        'Boss reward birth replay rejects birth-bearing states; spawning query is a false endpoint for non-Boss cases',
        'RunCookieRevival, RestoreCoopPlayerNative, scene lookup, and ClearEnvironmentState execution'
    )
    failure = $null
    cleanup = 'NOT_RUN'
}
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $chestText = [IO.File]::ReadAllText($chestPath)
    $lifeText = [IO.File]::ReadAllText($lifePath)
    $chestInput = $chestPath
    $environmentInput = $environmentPath
    if ($NegativeControl -ne 'none') {
        $needle = switch ($NegativeControl) {
            'target-tie' { 'if (distance >= nearest) continue;' }
            'byte51-drop' { 'packet[offset + 51] = (byte)life.revival;' }
            'restore-true' { 'RestoreCoopPlayer(false);' }
            'glitch-suppress' { 'plugin.SendEnvironmentRequest(__instance, EnvironmentChest, 1f);' }
        }
        $replacement = switch ($NegativeControl) {
            'target-tie' { 'if (distance > nearest) continue;' }
            'byte51-drop' { 'packet[offset + 51] = 0;' }
            'restore-true' { 'RestoreCoopPlayer(true);' }
            'glitch-suppress' {
                "if (__instance.IsGlitched) return false;`r`n            plugin.FxRecordEnvironmentRequest(__instance, EnvironmentChest);"
            }
        }
        $text = if ($NegativeControl -eq 'byte51-drop') { $lifeText }
            elseif ($NegativeControl -eq 'glitch-suppress') { [IO.File]::ReadAllText($environmentPath) }
            else { $chestText }
        $result.mutations = ([regex]::Matches($text, [regex]::Escape($needle))).Count
        if ($result.mutations -ne 1) { throw 'MUTATION_SHAPE' }
        if ($NegativeControl -eq 'byte51-drop') {
            $lifeText = $text.Replace($needle, $replacement)
        } elseif ($NegativeControl -eq 'glitch-suppress') {
            [IO.File]::WriteAllText($mutationPath, $text.Replace($needle, $replacement), [Text.UTF8Encoding]::new($false))
            $environmentInput = $mutationPath
        } else {
            [IO.File]::WriteAllText($mutationPath, $text.Replace($needle, $replacement), [Text.UTF8Encoding]::new($false))
            $chestInput = $mutationPath
        }
    }
    $wanted = @(
        @{ text = $lifeText; wanted = @(
            'MsgCoopLife', 'CoopLifeRecordSize', 'RescueDuration', 'CoopDownInput',
            'LifePhaseAlive', 'LifePhaseDowned', 'LifePhaseReviving', 'LifePhaseCancelled',
            'LifePhaseReviveCommitted', 'LifePhaseRecovering',
            'LifeReasonNone', 'LifeReasonLethal', 'LifeReasonProgress', 'LifeReasonRescuerMoved',
            'LifeReasonRescuerDamaged', 'LifeReasonRescuerLost', 'LifeReasonCommitted',
            'LifeReasonRecovered', 'LifeReasonFloorLoad', 'LifeReasonMidRunWait',
            'LifeProfileNone', 'LifeProfileDowned', 'LifeProfileReviving', 'LifeProfileRecovering',
            'CoopLife', 'coopLives', 'coopLifeRevision', 'receivedCoopLifeRevision', 'hasCoopLifeRevision',
            'coopLifeSendTimer', 'localDowned', 'localLifePhase', 'localRecoveryStart',
            'coopReviveCameraFeedback',
            'coopReviveRetries', 'coopProtectedPlayer', 'coopSavedPreventDamage', 'coopSavedCollisions',
            'coopSavedColor', 'coopProtectedPlayerId',
            'GetCoopLife', 'SetLifePhase', 'LifeIsDown', 'CoopSlotConnected', 'TryCoopPosition',
            'CoopTeamWiped', 'IsCoopDown', 'RestoreCoopPlayer', 'ApplyLocalCoopRevival',
            'CommitCoopRevival', 'BuildCoopLifePacket', 'BroadcastCoopLife', 'HandleCoopLife'
        ) }
        @{ text = [IO.File]::ReadAllText($vitalsPath); wanted = @(
            'PlayerVitals', 'playerVitals', 'localVitals', 'vitalsSendTimer', 'AcceptPlayerVitals'
        ) }
        @{ text = [IO.File]::ReadAllText($environmentInput); wanted = @(
            'MsgEnvironmentState', 'EnvironmentPacketSize', 'EnvironmentMinor', 'EnvironmentMajor',
            'EnvironmentObject', 'EnvironmentTableSpawn', 'EnvironmentChest', 'EnvironmentTrap',
            'EnvironmentAlive', 'EnvironmentBroken', 'EnvironmentSpawned', 'EnvironmentOpened',
            'EnvironmentDamaged', 'EnvironmentTriggered', 'EnvironmentFlipDirectionOffset',
            'EnvironmentAckApplied', 'EnvironmentAckTerminal', 'EnvironmentAckUnknown', 'EnvironmentAckBusy',
            'EnvironmentColumn', 'EnvironmentColumnCracked', 'EnvironmentFrozenIdCapacity',
            'EnvironmentSourceState', 'EnvironmentState', 'environmentStates', 'pendingEnvironmentStates',
            'environmentFrozenIdByInstance', 'environmentFrozenIdHits', 'environmentFrozenIdOverflows',
            'EnvironmentId', 'FrozenEnvironmentId', 'FrozenEnvironmentIdOf', 'FreezeEnvironmentId',
            'ComputeEnvironmentId',
            'OpenChestForClient', 'ChestOpenPrefix', 'ChestOpenPostfix', 'TryReplayChestOpen',
            'PublishEnvironmentState', 'BuildEnvironmentStatePacket', 'HandleEnvironmentState', 'TryReplayEnvironmentState'
        ) }
        @{ text = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerBossRewardChest.cs')); wanted = @('BossRewardChestPacketSize') }
        @{ text = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerChestCarrySource.cs')); wanted = @(
            'EnvironmentChestCarried', 'IsChestCarrySourceTerminal', 'FindChestCarrySource'
        ) }
        @{ text = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerCursePots.cs')); wanted = @('EnvironmentCursePot') }
        @{ text = [IO.File]::ReadAllText($dragunPath); wanted = @('EnvironmentDragunBridge') }
        @{ text = [IO.File]::ReadAllText($identityPath); wanted = @('ProtocolRevision') }
        @{ text = [IO.File]::ReadAllText($sessionPath); wanted = @('PeerTimeout') }
        @{ text = [IO.File]::ReadAllText($modPath); wanted = @('MaxPeers', 'Magic') }
    )
    $members = @()
    foreach ($unit in $wanted) {
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($unit.text).GetRoot()
        $plugin = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
        })
        if ($plugin.Count -ne 1) { throw 'PLUGIN_CLASS_SHAPE' }
        foreach ($member in $plugin[0].Members) {
            $names = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                @($member.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
            } elseif ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
                $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) {
                @($member.Identifier.ValueText)
            } else { @() }
            if (@($names | Where-Object { $unit.wanted -ccontains $_ }).Count) {
                $result.members += $names
                $members += $member.ToFullString()
            }
        }
        foreach ($name in $unit.wanted) {
            if (@($result.members | Where-Object { $_ -ceq $name }).Count -ne 1) {
                throw "MEMBER_SHAPE: $name"
            }
        }
    }
    $heroRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($heroPath)).GetRoot()
    $kind = @($heroRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'CoopRevivalKind'
    })
    if ($kind.Count -ne 1) { throw 'COOP_REVIVAL_KIND_SHAPE' }
    $shrineRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerShrineRules.cs'))).GetRoot()
    $birthResult = @($shrineRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'ShrineChestResult'
    })
    if ($birthResult.Count -ne 1) { throw 'SHRINE_CHEST_RESULT_SHAPE' }
    $product = [Text.StringBuilder]::new()
    [void]$product.AppendLine('using System;')
    [void]$product.AppendLine('using System.Collections;')
    [void]$product.AppendLine('using System.Collections.Generic;')
    [void]$product.AppendLine('using System.Reflection;')
    [void]$product.AppendLine('using System.Text;')
    [void]$product.AppendLine('using Dungeonator;')
    [void]$product.AppendLine('using HarmonyLib;')
    [void]$product.AppendLine('using UnityEngine;')
    [void]$product.AppendLine('public class DraGunRoomPlaceable : UnityEngine.Component { }')
    [void]$product.AppendLine('namespace EtgMultiplayer {')
    [void]$product.AppendLine('internal static class VitalsEquipmentWire { internal sealed class Page { public byte revision; public ushort length; public int index; public string text; public int width; } }')
    [void]$product.AppendLine($kind[0].ToFullString())
    [void]$product.AppendLine($birthResult[0].ToFullString())
    [void]$product.AppendLine('public partial class EtgMultiplayerPlugin {')
    foreach ($member in $members) { [void]$product.AppendLine($member) }
    [void]$product.AppendLine(@'
        private bool verboseLogs;
        private bool TryReplayGungeonEggHatch(int id, Vector2 position) { return false; }
        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source, bool strict)
        {
            return FindEnvironmentObject(id, kind, position, source);
        }

        internal static int RunMidRunWaitRegression()
        {
            int fails = 0;
            FxResetWorld();
            EtgMultiplayerPlugin host = FxEndpoint(false, 0, false);
            host.FxDisconnectPeer(2);
            host.FxDisconnectPeer(3);
            CoopLife waitLife = host.GetCoopLife(1);
            waitLife.downed = true;
            waitLife.deaths = 0;
            waitLife.revivedDeaths = 0;
            SetLifePhase(waitLife, LifePhaseDowned, LifeReasonMidRunWait);
            host.FxSetPeerPosition(1, new Vector2(1f, 0f));
            if (host.FindChestRevivalTarget(Vector2.zero) != -1) { Console.WriteLine("FAIL midrun-wait-not-chest-target"); fails++; }
            else { Console.WriteLine("PASS midrun-wait-not-chest-target"); }

            FxResetWorld();
            host = FxEndpoint(false, 0, false);
            host.FxDisconnectPeer(3);
            waitLife = host.GetCoopLife(1);
            waitLife.downed = true;
            waitLife.deaths = 0;
            waitLife.revivedDeaths = 0;
            SetLifePhase(waitLife, LifePhaseDowned, LifeReasonMidRunWait);
            host.FxSetPeerPosition(1, new Vector2(1f, 0f));
            host.FxDown(2, 1);
            host.FxSetPeerPosition(2, new Vector2(10f, 0f));
            if (host.FindChestRevivalTarget(Vector2.zero) != 2) { Console.WriteLine("FAIL midrun-wait-does-not-count-living"); fails++; }
            else { Console.WriteLine("PASS midrun-wait-does-not-count-living"); }

            FxResetWorld();
            host = FxEndpoint(false, 0, false);
            host.FxDisconnectPeer(2);
            host.FxDisconnectPeer(3);
            CoopLife zeroDeath = host.GetCoopLife(1);
            zeroDeath.downed = true;
            zeroDeath.deaths = 0;
            zeroDeath.revivedDeaths = 0;
            SetLifePhase(zeroDeath, LifePhaseDowned, LifeReasonLethal);
            host.FxSetPeerPosition(1, new Vector2(1f, 0f));
            if (host.FindChestRevivalTarget(Vector2.zero) != -1) { Console.WriteLine("FAIL zero-deaths-not-chest-target"); fails++; }
            else { Console.WriteLine("PASS zero-deaths-not-chest-target"); }

            FxResetWorld();
            host = FxEndpoint(false, 0, false);
            host.FxDisconnectPeer(2);
            host.FxDisconnectPeer(3);
            host.FxDown(1, 1);
            host.GetCoopLife(1).revivedDeaths = 1;
            host.FxSetPeerPosition(1, new Vector2(1f, 0f));
            if (host.FindChestRevivalTarget(Vector2.zero) != -1) { Console.WriteLine("FAIL already-revived-deaths-not-chest-target"); fails++; }
            else { Console.WriteLine("PASS already-revived-deaths-not-chest-target"); }

            return fails;
        }
'@)
    [void]$product.AppendLine('} }')
    [IO.File]::WriteAllText($membersPath, $product.ToString(), [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) {
        Copy-Item -LiteralPath (Join-Path $HarmonyDirectory $name) -Destination $output
    }
    $phases = @(
        @{ name = 'compile'; fileName = $compiler; args = @() },
        @{ name = 'test'; fileName = $executable; args = @($GameAssembly, $source) }
    )
    foreach ($phase in $phases) {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = $phase.fileName
        $start.UseShellExecute = $false
        $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        if ($phase.name -eq 'compile') {
            foreach ($argument in @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
                ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.dll')),
                ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.Core.dll')),
                ('-r:' + (Join-Path $output '0Harmony.dll')),
                ('-r:' + (Join-Path $output 'Mono.Cecil.dll')),
                "-out:$executable", $fixture, $chestInput, $protocolPath, $reliablePath,
                (Join-Path $source 'EtgMultiplayerTorchWire.cs'),
                (Join-Path $source 'EtgMultiplayerPacketSlice.cs'),
                (Join-Path $source 'EtgMultiplayerDemonFaceWaterWire.cs'), $membersPath)) {
                $start.ArgumentList.Add($argument)
            }
        } else {
            foreach ($argument in $phase.args) { $start.ArgumentList.Add($argument) }
        }
        $child = [Diagnostics.Process]::new()
        $child.StartInfo = $start
        [void]$child.Start()
        $children.Add($child)
        $stdout = $child.StandardOutput.ReadToEndAsync()
        $stderr = $child.StandardError.ReadToEndAsync()
        $child.WaitForExit()
        $text = $stdout.Result + $stderr.Result
        [IO.File]::WriteAllText((Join-Path $output ($phase.name + '.log')), $text,
            [Text.UTF8Encoding]::new($false))
        Write-Output "$($phase.name) exit=$($child.ExitCode) terminal=EXITED waited=true drained=true"
        if ($text) { Write-Output $text.TrimEnd() }
        if ($phase.name -eq 'compile') {
            $result.compileExit = $child.ExitCode
            if ($child.ExitCode -ne 0) { throw 'CLR_COMPILE_FAILED' }
        } else {
            $result.testExit = $child.ExitCode
            $summary = [regex]::Match($text, 'SUMMARY checks=(\d+) failures=(\d+) nativeUnityExecution=false')
            if (-not $summary.Success) { throw 'CLR_SUMMARY_MISSING' }
            $result.checks = [int]$summary.Groups[1].Value
            $result.failures = [int]$summary.Groups[2].Value
            if ($NegativeControl -eq 'none') {
                if ($child.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'CLR_BEHAVIOR_FAILED' }
                $midRunCheckCs = Join-Path $output 'MidRunWaitRegression.cs'
                $midRunCheckExe = Join-Path $output 'MidRunWaitRegression.exe'
                [IO.File]::WriteAllText($midRunCheckCs, 'public static class MidRunWaitDriver { public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunMidRunWaitRegression(); } }', [Text.UTF8Encoding]::new($false))
                $mrOut = & $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 `
                    ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.dll')) `
                    "-r:$executable" "-out:$midRunCheckExe" $midRunCheckCs 2>&1
                if ($LASTEXITCODE -ne 0) { throw ('MIDRUN_REGRESSION_COMPILE_FAILED: ' + ($mrOut -join "`n")) }
                $mrRun = & $midRunCheckExe 2>&1
                if ($mrRun) { Write-Output ($mrRun -join "`n") }
                if ($LASTEXITCODE -ne 0) { throw 'MIDRUN_REGRESSION_FAILED' }
            } else {
                $expected = switch ($NegativeControl) {
                    'target-tie' { 'FAIL actual equidistant down target prefers lower slot' }
                    'byte51-drop' { 'FAIL actual 0x60 byte51 encodes Chest kind' }
                    'restore-true' { 'FAIL actual chest native tail avoids ordinary one two' }
                    'glitch-suppress' { 'FAIL actual guest glitch chest forwards its shared chest request' }
                }
                if ($child.ExitCode -ne 1 -or $result.failures -eq 0 -or -not $text.Contains($expected)) {
                    throw 'NEGATIVE_CONTROL_NOT_BEHAVIOR_FAILURE'
                }
            }
        }
    }
} catch {
    $result.failure = $_.Exception.Message
    throw
} finally {
    try {
        foreach ($child in $children) {
            if (-not $child.HasExited) { throw 'OWN_CHILD_STILL_RUNNING' }
        }
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $cursor = $output
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'OUTPUT_REPARSE_ANCESTOR'
            }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        $scratch = @($membersPath, $mutationPath, $executable, (Join-Path $output 'MidRunWaitRegression.cs'), (Join-Path $output 'MidRunWaitRegression.exe')) +
            @($dependencies | ForEach-Object { Join-Path $output $_ })
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) {
                throw 'SCRATCH_OUTSIDE_OUTPUT'
            }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                    throw 'SCRATCH_REPARSE'
                }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
        }
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $result.cleanup = 'DELETED_SCRATCH_LIGHT_EVIDENCE_RETAINED'
    } catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        throw
    } finally {
        foreach ($child in $children) { $child.Dispose() }
        [IO.File]::WriteAllText((Join-Path $output 'result.json'),
            ($result | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
    }
}
