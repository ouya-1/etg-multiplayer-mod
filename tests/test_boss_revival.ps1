param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = '',
    [ValidateSet('none', 'drop-room-filter', 'restore-room-filter', 'drop-death-filter', 'drop-kind', 'restore-true', 'drop-installation')][string]$NegativeControl = 'none',
    [string]$GameAssembly = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\EtG_Data\Managed\Assembly-CSharp.dll',
    [string]$ParserDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\sync_audit\bin\Debug\net8.0',
    [string]$HarmonyDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\BepInEx\core',
    [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
if ($GameRoot) {
    $GameAssembly = Join-Path $GameRoot 'EtG_Data/Managed/Assembly-CSharp.dll'
    $HarmonyDirectory = Join-Path $GameRoot 'BepInEx/core'
    if (-not $PSBoundParameters.ContainsKey('ParserDirectory')) {
        $ParserDirectory = Join-Path $GameRoot 'multiplayer_mod/tools/sync_audit/bin/Debug/net8.0'
    }
}
if (-not $SourceDirectory) { $SourceDirectory = Join-Path (Split-Path -Parent $PSScriptRoot) 'src' }
$source = [IO.Path]::GetFullPath($SourceDirectory).TrimEnd('\', '/')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\', '/')
if (-not [string]::Equals([IO.Path]::GetDirectoryName($output).TrimEnd('\', '/'), $temp,
        [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_NOT_FRESH' }
$fixture = Join-Path $PSScriptRoot 'BossRevivalTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bossPath = Join-Path $source 'EtgMultiplayerBossRevival.cs'
$lifePath = Join-Path $source 'EtgMultiplayerLifecycle.cs'
$heroPath = Join-Path $source 'EtgMultiplayerHeroSacrifice.cs'
$identityPath = Join-Path $source 'EtgMultiplayerIdentity.cs'
$combatPath = Join-Path $source 'EtgMultiplayerCombat.cs'
$protocolPath = Join-Path $source 'EtgMultiplayerProtocol.cs'
$cookiePath = Join-Path $source 'EtgMultiplayerFriendshipCookie.cs'
$floorsPath = Join-Path $source 'EtgMultiplayerFloors.cs'
$reconnectPath = Join-Path $source 'EtgMultiplayerReconnect.cs'
$environmentPath = Join-Path $source 'EtgMultiplayerEnvironment.cs'
$worldLootPath = Join-Path $source 'EtgMultiplayerWorldLoot.cs'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
foreach ($path in @($fixture, $compiler, $bossPath, $lifePath, $heroPath, $identityPath, $combatPath,
    $protocolPath, $cookiePath, $floorsPath, $reconnectPath, $environmentPath, $worldLootPath, $GameAssembly)) {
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

function Get-PluginMemberText([string]$Text, [string[]]$Wanted) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text).GetRoot()
    $plugins = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
    })
    if ($plugins.Count -ne 1) { throw 'PLUGIN_CLASS_SHAPE' }
    $texts = [Collections.Generic.List[string]]::new()
    $names = [Collections.Generic.List[string]]::new()
    foreach ($member in $plugins[0].Members) {
        $declared = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($member.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
        } elseif ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
            $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) {
            @($member.Identifier.ValueText)
        } else {
            @()
        }
        $selected = @($declared | Where-Object { $Wanted -ccontains $_ })
        if ($selected.Count) {
            $texts.Add($member.ToFullString())
            foreach ($name in $selected) { $names.Add($name) }
        }
    }
    foreach ($name in $Wanted) {
        if (@($names | Where-Object { $_ -ceq $name }).Count -ne 1) {
            throw "MEMBER_SHAPE: $name"
        }
    }
    return [string[]]$texts
}

$result = [ordered]@{
    sourceDirectory = $source
    outputDirectory = $output
    negativeControl = $NegativeControl
    mutationCount = 0
    compileExit = $null
    testExit = $null
    checks = 0
    failures = 0
    nativeBindings = $null
    harmonyTargets = $null
    nativeUnityExecution = $false
    gameAssemblyLoaded = $false
    cancellationSourceOnly = $true
    fakeBoundaries = @(
        'Unity/GameManager/PlayerController/RoomHandler bodies',
        'transport, scheduler, scene and unrelated feature hooks',
        'ordinary native restoration internals and cookie visual bodies'
    )
    failure = $null
    cleanup = 'NOT_RUN'
}
Write-Output "BOSS_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$owner = (Get-Acl -LiteralPath $output).Owner
$membersPath = Join-Path $output 'ProductMembers.cs'
$mutationPath = Join-Path $output 'BossRevivalMutation.cs'
$executable = Join-Path $output 'BossRevivalTests.exe'
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $lifeWanted = @(
        'MsgCoopLife', 'CoopLifeRecordSize', 'RescueDuration',
        'LifePhaseAlive', 'LifePhaseDowned', 'LifePhaseReviving', 'LifePhaseCancelled',
        'LifePhaseReviveCommitted', 'LifePhaseRecovering',
        'LifeReasonNone', 'LifeReasonLethal', 'LifeReasonProgress', 'LifeReasonRescuerMoved',
        'LifeReasonRescuerDamaged', 'LifeReasonRescuerLost', 'LifeReasonCommitted',
        'LifeReasonRecovered', 'LifeReasonFloorLoad', 'LifeReasonMidRunWait',
        'LifeProfileNone', 'LifeProfileDowned', 'LifeProfileReviving', 'LifeProfileRecovering',
        'CoopLife', 'coopLives', 'coopLifeRevision', 'receivedCoopLifeRevision', 'hasCoopLifeRevision',
        'coopLifeStaleSlots', 'localDowned', 'localLifePhase', 'localRecoveryStart', 'coopReviveCameraFeedback',
        'coopReviveRetries',
        'coopProtectedPlayer', 'coopProtectedPlayerId', 'coopSavedPreventDamage',
        'coopSavedCollisions', 'coopSavedColor',
        'GetCoopLife', 'SetLifePhase', 'LifeIsDown', 'CoopSlotConnected', 'CommitCoopRevival',
        'BuildCoopLifePacket', 'BroadcastCoopLife', 'HandleCoopLife', 'ApplyLocalCoopRevival',
        'RestoreCoopPlayer'
    )
    $lifeMembers = @(Get-PluginMemberText ([IO.File]::ReadAllText($lifePath)) $lifeWanted)
    $heroMembers = @(Get-PluginMemberText ([IO.File]::ReadAllText($heroPath)) @(
        'localHeroEligible', 'heroSacrificePlayer', 'heroSacrificeRoutine'
    ))
    $identityMembers = @(Get-PluginMemberText ([IO.File]::ReadAllText($identityPath)) @(
        'ReadParticipantId'
    ))
    $combatMembers = @(Get-PluginMemberText ([IO.File]::ReadAllText($combatPath)) @(
        'IsFinite'
    ))
    $heroRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($heroPath)).GetRoot()
    $kinds = @($heroRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'CoopRevivalKind'
    })
    if ($kinds.Count -ne 1) { throw 'COOP_REVIVAL_KIND_SHAPE' }
    $protocolRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($protocolPath)).GetRoot()
    $protocols = @($protocolRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'WireProtocol'
    })
    if ($protocols.Count -ne 1) { throw 'WIRE_PROTOCOL_SHAPE' }
    $revisions = @($protocols[0].Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -eq 'Revision' }).Count -eq 1
    })
    if ($revisions.Count -ne 1) { throw 'PROTOCOL_REVISION_SHAPE' }
    $product = [Text.StringBuilder]::new()
    [void]$product.AppendLine('using System;')
    [void]$product.AppendLine('using System.Collections;')
    [void]$product.AppendLine('using System.Collections.Generic;')
    [void]$product.AppendLine('using System.Reflection;')
    [void]$product.AppendLine('using System.Reflection.Emit;')
    [void]$product.AppendLine('using Dungeonator;')
    [void]$product.AppendLine('using HarmonyLib;')
    [void]$product.AppendLine('using UnityEngine;')
    [void]$product.AppendLine('namespace EtgMultiplayer {')
    [void]$product.AppendLine((& "$PSScriptRoot/extract_envelope_guid.ps1" $protocolRoot.ToFullString()))
    [void]$product.AppendLine($kinds[0].ToFullString())
    [void]$product.AppendLine('public static class WireProtocol {')
    [void]$product.AppendLine($revisions[0].ToFullString())
    [void]$product.AppendLine('}')
    [void]$product.AppendLine('public partial class EtgMultiplayerPlugin {')
    foreach ($member in $lifeMembers) { [void]$product.AppendLine($member) }
    foreach ($member in $heroMembers) { [void]$product.AppendLine($member) }
    foreach ($member in $identityMembers) { [void]$product.AppendLine($member) }
    foreach ($member in $combatMembers) { [void]$product.AppendLine($member) }
    $worldLootText = [IO.File]::ReadAllText($worldLootPath)
    $worldLootRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($worldLootText).GetRoot()
    $installer = @($worldLootRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'InstallWorldLootHooks'
    })
    if ($installer.Count -ne 1) { throw 'WORLD_LOOT_INSTALLER_SHAPE' }
    $installStatements = @($installer[0].Body.Statements | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax]) {
            @($_.Declaration.Variables | Where-Object {
                $_.Identifier.ValueText -in @('hooks', 'bossClear')
            }).Count -gt 0
        } else {
            $_.ToString() -match '"(BossRoomRewardTranspiler|BossPedestalRevivalTranspiler|BossResurrectionTranspiler)"'
        }
    })
    if ($NegativeControl -eq 'drop-installation') {
        $omitted = @($installStatements | Where-Object { $_.ToString().Contains('"BossRoomRewardTranspiler"') })
        $result.mutationCount = $omitted.Count
        if ($result.mutationCount -ne 1) { throw 'INSTALLATION_MUTATION_SHAPE' }
        $installStatements = @($installStatements | Where-Object {
            -not $_.ToString().Contains('"BossRoomRewardTranspiler"')
        })
    }
    [void]$product.AppendLine('internal static void FxInstallBossHooks(Harmony harmony) {')
    foreach ($statement in $installStatements) { [void]$product.AppendLine($statement.ToFullString()) }
    [void]$product.AppendLine('}')
    [void]$product.AppendLine('} }')
    [IO.File]::WriteAllText($membersPath, $product.ToString(), [Text.UTF8Encoding]::new($false))

    $compileSource = $bossPath
    if ($NegativeControl -ne 'none' -and $NegativeControl -ne 'drop-installation') {
        $needle = switch ($NegativeControl) {
            'drop-room-filter' { 'if (!life.downed || life.deaths <= 0 || life.reason == LifeReasonMidRunWait) continue;' }
            'restore-room-filter' { 'if (!life.downed || life.deaths <= 0 || life.reason == LifeReasonMidRunWait) continue;' }
            'drop-death-filter' { 'if (!life.downed || life.deaths <= 0 || life.reason == LifeReasonMidRunWait) continue;' }
            'drop-kind' { 'if (commit) CommitCoopRevival(slot, life.deaths, -1, hostFloorCounter, CoopRevivalKind.Boss);' }
            'restore-true' { 'RestoreCoopPlayer(false);' }
        }
        $replacement = switch ($NegativeControl) {
            'drop-room-filter' { 'if (!life.downed || life.deaths <= 0) continue;' }
            'restore-room-filter' { 'if (!life.downed || life.deaths <= 0 || life.reason == LifeReasonMidRunWait || life.anchor.GetAbsoluteRoom() != room) continue;' }
            'drop-death-filter' { 'if (!life.downed || life.reason == LifeReasonMidRunWait) continue;' }
            'drop-kind' { 'if (commit) CommitCoopRevival(slot, life.deaths, -1, hostFloorCounter, CoopRevivalKind.Ordinary);' }
            'restore-true' { 'RestoreCoopPlayer(true);' }
        }
        $text = [IO.File]::ReadAllText($bossPath)
        $result.mutationCount = ([regex]::Matches($text, [regex]::Escape($needle))).Count
        if ($result.mutationCount -ne 1) { throw 'MUTATION_SHAPE' }
        [IO.File]::WriteAllText($mutationPath, $text.Replace($needle, $replacement),
            [Text.UTF8Encoding]::new($false))
        $compileSource = $mutationPath
    }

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
        $start.WorkingDirectory = $output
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
                "-out:$executable", $fixture, $compileSource, $membersPath)) {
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
            if ($child.ExitCode -ne 0) {
                if ($NegativeControl -ne 'none') { throw 'NEGATIVE_CONTROL_COMPILE_FAILED' }
                throw 'CLR_COMPILE_FAILED'
            }
        } else {
            $result.testExit = $child.ExitCode
            $summary = [regex]::Match($text,
                'SUMMARY checks=(\d+) failures=(\d+) nativeUnityExecution=false gameAssemblyLoaded=false cancellationSourceOnly=true')
            if (-not $summary.Success) { throw 'CLR_SUMMARY_MISSING' }
            $result.checks = [int]$summary.Groups[1].Value
            $result.failures = [int]$summary.Groups[2].Value
            $bindings = [regex]::Match($text,
                'NATIVE_BINDINGS bossRoom=(\d+) pedestal=(\d+) resurrection=(\d+) total=(\d+)')
            if ($bindings.Success) { $result.nativeBindings = $bindings.Value }
            $harmonyTargets = [regex]::Match($text, 'HARMONY_TARGETS patched=(\d+) expected=3 targets=fake gameAssemblyLoaded=false')
            if ($harmonyTargets.Success) { $result.harmonyTargets = $harmonyTargets.Value }
            if ($NegativeControl -eq 'none') {
                if ($child.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'CLR_BEHAVIOR_FAILED' }
                if (-not $bindings.Success -or $bindings.Groups[4].Value -ne '5') {
                    throw 'CLR_NATIVE_BINDINGS_FAILED'
                }
                if (-not $harmonyTargets.Success -or $harmonyTargets.Groups[1].Value -ne '3') {
                    throw 'CLR_HARMONY_INSTALLATION_FAILED'
                }
            } else {
                $expected = switch ($NegativeControl) {
                    'drop-room-filter' { 'FAIL actual boss selection excludes midrun wait from reward marker' }
                    'restore-room-filter' { 'FAIL actual boss landing revives other-room same-floor downed player' }
                    'drop-death-filter' { 'FAIL actual boss selection excludes zero-death downed record' }
                    'drop-kind' { 'FAIL actual 0x60 byte51 encodes Boss five' }
                    'restore-true' { 'FAIL actual boss tail keeps six health and robot armor' }
                    'drop-installation' { 'FAIL Harmony first reward pedestal is armed by product installer' }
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
        $scratch = @($membersPath, $mutationPath, $executable) +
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
