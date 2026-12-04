param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'nearest-tie', 'fullrevive-drop', 'ordinary-heal-tail', 'waiting-target', 'vulnerability')][string]$NegativeControl = 'none',
    [string]$ParserDirectory = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'multiplayer_mod\tools\sync_audit\bin\Debug\net8.0')
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$source = [IO.Path]::GetFullPath($SourceDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $temp) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_NOT_FRESH' }
$cookiePath = Join-Path $source 'EtgMultiplayerFriendshipCookie.cs'
$lifePath = Join-Path $source 'EtgMultiplayerLifecycle.cs'
$effectsPath = Join-Path $source 'EtgMultiplayerActiveEffects.cs'
$fixture = Join-Path $PSScriptRoot 'FriendshipCookieTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
foreach ($path in @($cookiePath, $lifePath, $effectsPath, $fixture, $compiler)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
Write-Output "COOKIE_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$owner = (Get-Acl -LiteralPath $output).Owner
$cookieScratch = Join-Path $output 'CookieMutation.cs'
$membersPath = Join-Path $output 'ProductMembers.cs'
$executable = Join-Path $output 'FriendshipCookieTests.exe'
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$result = [ordered]@{ sourceDirectory = $source; negativeControl = $NegativeControl; mutations = 0
    compileExit = $null; testExit = $null; checks = 0; failures = 0; members = @()
    nativeUnityExecution = $false; failure = $null; cleanup = 'NOT_RUN'
    fakeBoundaries = @('Unity objects/physics/HUD', 'native IEnumerator with pause/clip yields', 'native restoration/pit/status'
        'coroutine scheduler', 'active Submit/other profiles', 'transport/broadcast/clock/run statistics', 'Harmony synthetic instructions') }
try {
    foreach ($name in 'Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') { Add-Type -Path (Join-Path $ParserDirectory $name) }
    $cookieInput = $cookiePath
    $lifeText = [IO.File]::ReadAllText($lifePath)
    if ($NegativeControl -ne 'none') {
        $needle = switch ($NegativeControl) {
            nearest-tie { 'if (distance >= nearest) continue;' }
            fullrevive-drop { 'packet[offset + 51] = (byte)life.revival;' }
            ordinary-heal-tail { 'RestoreCoopPlayer(false);' }
            waiting-target { 'if (life.reason == LifeReasonMidRunWait || life.deaths <= 0) continue;' }
            vulnerability { 'if (player.healthHaver != null) player.healthHaver.IsVulnerable = true;' }
        }
        $replacement = switch ($NegativeControl) {
            nearest-tie { 'if (distance > nearest) continue;' }
            fullrevive-drop { 'packet[offset + 51] = 0;' }
            ordinary-heal-tail { 'RestoreCoopPlayer(true);' }
            waiting-target { '' }
            vulnerability { '' }
        }
        $text = if ($NegativeControl -eq 'fullrevive-drop') { $lifeText } else { [IO.File]::ReadAllText($cookiePath) }
        $result.mutations = ([regex]::Matches($text, [regex]::Escape($needle))).Count
        if ($result.mutations -ne 1) { throw 'MUTATION_SHAPE' }
        if ($NegativeControl -eq 'fullrevive-drop') { $lifeText = $text.Replace($needle, $replacement) }
        else {
            [IO.File]::WriteAllText($cookieScratch, $text.Replace($needle, $replacement), [Text.UTF8Encoding]::new($false))
            $cookieInput = $cookieScratch
        }
    }
    $wanted = @('MsgCoopLife', 'CoopLifeRecordSize', 'RescueDuration', 'RecoverySeconds', 'LifePhaseAlive', 'LifePhaseDowned'
        'LifePhaseReviving', 'LifePhaseCancelled', 'LifePhaseReviveCommitted', 'LifePhaseRecovering', 'LifeReasonNone', 'LifeReasonLethal'
        'LifeReasonProgress', 'LifeReasonRescuerMoved', 'LifeReasonRescuerDamaged', 'LifeReasonRescuerLost', 'LifeReasonCommitted'
        'LifeReasonRecovered', 'LifeReasonFloorLoad', 'LifeReasonMidRunWait', 'LifeProfileNone', 'LifeProfileDowned', 'LifeProfileReviving', 'LifeProfileRecovering'
        'CoopLife', 'coopLives', 'coopLifeRevision', 'receivedCoopLifeRevision', 'hasCoopLifeRevision', 'localLifePhase', 'localRecoveryStart'
        'coopReviveCameraFeedback', 'coopReviveRetries', 'coopLifeStaleSlots', 'coopProtectedPlayer', 'coopProtectedPlayerId'
        'coopSavedPreventDamage', 'coopSavedCollisions', 'coopSavedColor', 'GetCoopLife', 'SetLifePhase', 'LifeIsDown', 'CoopSlotConnected'
        'TryCoopPosition', 'IsCoopDown', 'ObserveCoopVitals', 'CommitCoopRevival', 'BuildCoopLifePacket', 'BroadcastCoopLife'
        'HandleCoopLife', 'ApplyLocalCoopRevival', 'RestoreCoopPlayer', 'PrepareCoopFloorLoad', 'ResetCoopSession')
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($lifeText).GetRoot()
    $plugin = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' })
    if ($plugin.Count -ne 1) { throw 'LIFECYCLE_CLASS_SHAPE' }
    $members = foreach ($member in $plugin[0].Members) {
        $names = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($member.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
        } elseif ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
            $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) { @($member.Identifier.ValueText) } else { @() }
        if (@($names | Where-Object { $wanted -contains $_ }).Count) {
            $result.members += $names
            $member.ToFullString()
        }
    }
    foreach ($name in $wanted) { if (@($result.members | Where-Object { $_ -eq $name }).Count -ne 1) { throw "MEMBER_SHAPE: $name" } }
    $effects = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($effectsPath)).GetRoot()
    $prefix = @($effects.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'ActiveItemHealPrefix' })
    if ($prefix.Count -ne 1) { throw 'HEAL_PREFIX_SHAPE' }
    $members += $prefix[0].ToFullString()
    $result.members += 'ActiveItemHealPrefix'
    $hero = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerHeroSacrifice.cs'))).GetRoot()
    $revival = @($hero.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'CoopRevivalKind' })
    if ($revival.Count -ne 1) { throw 'REVIVAL_KIND_SHAPE' }
    [IO.File]::WriteAllText($membersPath, "using System;`nusing System.Collections;`nusing System.Collections.Generic;`nusing Dungeonator;`nusing HarmonyLib;`nusing UnityEngine;`nnamespace EtgMultiplayer {`n$($revival[0].ToFullString())`npublic partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n} }", [Text.UTF8Encoding]::new($false))
    foreach ($phase in 'compile', 'test') {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = if ($phase -eq 'compile') { $compiler } else { $executable }
        $start.UseShellExecute = $false; $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
        if ($phase -eq 'compile') {
            foreach ($argument in @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
                ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.dll')),
                ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.Core.dll')),
                "-out:$executable", $fixture, $cookieInput, $membersPath,
                (Join-Path $source 'CoopSignalState.cs'), (Join-Path $source 'EtgMultiplayerProtocol.cs'),
                (Join-Path $source 'EtgMultiplayerReliableStream.cs'))) {
                $start.ArgumentList.Add($argument)
            }
        }
        $child = [Diagnostics.Process]::new(); $child.StartInfo = $start
        [void]$child.Start(); $children.Add($child)
        $stdout = $child.StandardOutput.ReadToEndAsync(); $stderr = $child.StandardError.ReadToEndAsync()
        $child.WaitForExit()
        $text = $stdout.Result + $stderr.Result
        [IO.File]::WriteAllText((Join-Path $output "$phase.log"), $text, [Text.UTF8Encoding]::new($false))
        Write-Output "$phase exit=$($child.ExitCode) terminal=EXITED drained=true"
        if ($text) { Write-Output $text.TrimEnd() }
        if ($phase -eq 'compile') {
            $result.compileExit = $child.ExitCode
            if ($child.ExitCode -ne 0) { throw 'CLR_COMPILE_FAILED_NOT_NEGATIVE_EVIDENCE' }
        } else {
            $result.testExit = $child.ExitCode
            $summary = [regex]::Match($text, 'SUMMARY checks=(\d+) failures=(\d+) nativeUnityExecution=false')
            if (-not $summary.Success) { throw 'CLR_SUMMARY_MISSING' }
            $result.checks = [int]$summary.Groups[1].Value; $result.failures = [int]$summary.Groups[2].Value
            if ($NegativeControl -eq 'none' -and ($child.ExitCode -ne 0 -or $result.failures -ne 0)) { throw 'CLR_BEHAVIOR_FAILED' }
            if ($NegativeControl -ne 'none') {
                $expected = switch ($NegativeControl) {
                    nearest-tie { 'FAIL nearest and lower-slot tie' }
                    fullrevive-drop { 'FAIL full revival survives codec' }
                    ordinary-heal-tail { 'FAIL full native tail not one-HP overwrite' }
                    waiting-target { 'FAIL midrun waiting target excluded' }
                    vulnerability { 'FAIL direct cookie retirement restores vulnerability' }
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
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        $scratch = @($cookieScratch, $membersPath, $executable)
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
        }
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $result.cleanup = 'DELETED_SCRATCH_LIGHT_EVIDENCE_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        foreach ($child in $children) { $child.Dispose() }
        [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($result | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    }
}
