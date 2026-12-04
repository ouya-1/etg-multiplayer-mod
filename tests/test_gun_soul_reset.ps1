param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'select-last', 'client-reroll', 'release-armor')][string]$NegativeControl = 'none',
    [string]$ParserDirectory = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'multiplayer_mod\tools\sync_audit\bin\Debug\net8.0'),
    [string]$HarmonyDirectory = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'BepInEx\core'),
    [string]$GameAssembly = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'EtG_Data\Managed\Assembly-CSharp.dll')
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$source = [IO.Path]::GetFullPath($SourceDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $temp -or (Test-Path -LiteralPath $output)) { throw 'OUTPUT_MUST_BE_FRESH_TEMP_CHILD' }
$fixture = Join-Path $PSScriptRoot 'GunSoulResetTests.cs'
$products = @('EtgMultiplayerGunSoulReset.cs', 'EtgMultiplayerGunSoulWorld.cs', 'EtgMultiplayerGunSoulResetWire.cs',
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerPacketSlice.cs')
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
foreach ($path in (@($fixture, $compiler, $GameAssembly) + @($products | ForEach-Object { Join-Path $source $_ }) + @($dependencies | ForEach-Object { Join-Path $HarmonyDirectory $_ }))) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
Write-Output "GUN_SOUL_RESET_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$owner = (Get-Acl -LiteralPath $output).Owner
$membersPath = Join-Path $output 'ProductMembers.cs'
$mutationPath = Join-Path $output 'ProductMutation.cs'
$executable = Join-Path $output 'GunSoulResetTests.exe'
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$result = [ordered]@{ sourceDirectory = $source; negativeControl = $NegativeControl; mutations = 0
    compileExit = $null; testExit = $null; checks = 0; failures = 0; members = @()
    nativeUnityExecution = $false; failure = $null; cleanup = 'NOT_RUN'
    fakeBoundaries = @('native Continue/co-op HUD dispatch', 'Dungeon native coroutine and Room reset/placement dispatch',
        'Unity/physics/health/input', 'transport with real envelope decode and owned inner bytes', 'coroutine scheduler', 'native restoration/status/pit') }
try {
    foreach ($name in 'Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') { Add-Type -Path (Join-Path $ParserDirectory $name) }
    $members = [Collections.Generic.List[string]]::new()
    $requests = @{
        'EtgMultiplayerHeroSacrifice.cs' = @('CoopRevivalKind')
        'EtgMultiplayerLifecycle.cs' = @('CoopLife', 'GetCoopLife', 'CommitCoopRevival', 'RestoreCoopPlayer')
        'EtgMultiplayerFriendshipCookie.cs' = @('cookieRevivingPlayer', 'CookieRevivalOtherPlayer', 'CookieRevivalPlayerUI')
        'EtgMultiplayerWorld.cs' = @('WrapWithScope', 'WrapWorldPacket', 'BroadcastWorldPacket', 'SendWorldPacket')
        'EtgMultiplayerRooms.cs' = @('ClientRoomMutationGuard')
    }
    foreach ($entry in $requests.GetEnumerator()) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source $entry.Key))).GetRoot()
        if ($entry.Key -eq 'EtgMultiplayerHeroSacrifice.cs') {
            $kind = @($tree.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -eq 'CoopRevivalKind' })
            if ($kind.Count -ne 1) { throw 'REVIVAL_KIND_SHAPE' }
            $revivalKind = $kind[0].ToFullString()
            $result.members += 'CoopRevivalKind'
            continue
        }
        $classes = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' })
        if ($classes.Count -ne 1) { throw "CLASS_SHAPE: $($entry.Key)" }
        foreach ($member in $classes[0].Members) {
            $names = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                @($member.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
            } elseif ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
                $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) { @($member.Identifier.ValueText) } else { @() }
            if (@($names | Where-Object { $entry.Value -contains $_ }).Count) { $members.Add($member.ToFullString()); $result.members += $names }
        }
        foreach ($name in $entry.Value) { if (@($result.members | Where-Object { $_ -eq $name }).Count -ne 1) { throw "MEMBER_SHAPE: $name" } }
    }
    [IO.File]::WriteAllText($membersPath, "using System;`nusing System.Collections;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n} $revivalKind }", [Text.UTF8Encoding]::new($false))
    $inputs = @($products | ForEach-Object { Join-Path $source $_ })
    if ($NegativeControl -ne 'none') {
        $index = if ($NegativeControl -eq 'select-last') { 0 } else { 1 }
        $needle = switch ($NegativeControl) {
            select-last { 'if (waiting && selected < 0) selected = slot;' }
            client-reroll { 'return true;' }
            release-armor { 'health.Armor = armor;' }
        }
        $text = [IO.File]::ReadAllText($inputs[$index])
        if ($NegativeControl -eq 'client-reroll') {
            $needle = "if (reinforcements != null) reinforcements.Clear();`n            return true;"
            $replacement = "if (reinforcements != null) reinforcements.Clear();`n            return false;"
        } else {
            $replacement = if ($NegativeControl -eq 'select-last') { 'if (waiting) selected = slot;' } else { 'health.Armor = 6f;' }
        }
        $result.mutations = ([regex]::Matches($text, [regex]::Escape($needle))).Count
        if ($result.mutations -ne 1) { throw 'MUTATION_SHAPE' }
        [IO.File]::WriteAllText($mutationPath, $text.Replace($needle, $replacement), [Text.UTF8Encoding]::new($false))
        $inputs[$index] = $mutationPath
    }
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $HarmonyDirectory $name) -Destination $output }
    foreach ($phase in 'compile', 'test') {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = if ($phase -eq 'compile') { $compiler } else { $executable }
        $start.UseShellExecute = $false; $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
        if ($phase -eq 'compile') {
            foreach ($argument in (@('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
                ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.dll')),
                ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.Core.dll')),
                ('-r:' + (Join-Path $output '0Harmony.dll')), ('-r:' + (Join-Path $output 'Mono.Cecil.dll')),
                "-out:$executable", $fixture, $membersPath) + $inputs)) { $start.ArgumentList.Add($argument) }
        }
        else { $start.ArgumentList.Add($GameAssembly) }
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
            if ($child.ExitCode -ne 0) { throw 'CLR_COMPILE_FAILED_NOT_BEHAVIOR_EVIDENCE' }
        } else {
            $result.testExit = $child.ExitCode
            $summary = [regex]::Match($text, 'SUMMARY checks=(\d+) failures=(\d+) nativeUnityExecution=false')
            if (-not $summary.Success) { throw 'CLR_SUMMARY_MISSING' }
            $result.checks = [int]$summary.Groups[1].Value; $result.failures = [int]$summary.Groups[2].Value
            if ($NegativeControl -eq 'none' -and ($child.ExitCode -ne 0 -or $result.failures -ne 0)) { throw 'CLR_BEHAVIOR_FAILED' }
            if ($NegativeControl -ne 'none') {
                $expected = switch ($NegativeControl) {
                    select-last { 'FAIL lowest connected waiting holder wins' }
                    client-reroll { 'FAIL client does not reroll placement' }
                    release-armor { 'FAIL selected two-armor and other downed ownership' }
                }
                if ($child.ExitCode -ne 1 -or $result.failures -eq 0 -or -not $text.Contains($expected)) { throw 'NEGATIVE_CONTROL_NOT_BEHAVIOR_FAILURE' }
            }
        }
    }
} catch { $result.failure = $_.Exception.Message; throw }
finally {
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
        $scratch = @($membersPath, $mutationPath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if (((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_OR_PATH_CHANGED' }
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
