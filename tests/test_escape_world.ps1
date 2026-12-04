param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm541-clr-' + [guid]::NewGuid().ToString('N'))),
    [string]$ParserDirectory = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'multiplayer_mod\tools\sync_audit\bin\Debug\net8.0'),
    [ValidateSet('none', 'occupied', 'projectiles', 'arrival', 'beam', 'rope-generation')][string]$NegativeControl = 'none',
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_NOT_TEMP' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_NOT_FRESH' }
$source = [IO.Path]::GetFullPath($SourceDirectory)
$game = $GameDirectory
$escapePath = Join-Path $source 'EtgMultiplayerEscapeWorld.cs'
$effectsPath = Join-Path $source 'EtgMultiplayerActiveEffects.cs'
$fixturePath = Join-Path $PSScriptRoot 'EscapeWorldTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$nativePath = Join-Path $game 'EtG_Data\Managed\Assembly-CSharp.dll'
$cecilPath = Join-Path $game 'BepInEx\core\Mono.Cecil.dll'
foreach ($inputPath in @($escapePath, $effectsPath, $fixturePath, $compiler, $nativePath, $cecilPath)) {
    if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw "INPUT_MISSING: $inputPath" }
}
Write-Output "ESCAPE_WORLD_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$owner = (Get-Acl -LiteralPath $output).Owner
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$scratch = @((Join-Path $output 'EscapeWorld.cs'), (Join-Path $output 'ProductMembers.cs'), (Join-Path $output 'EscapeWorldTests.exe'))
$result = [ordered]@{
    sourceDirectory = $source; negativeControl = $NegativeControl; mutations = 0
    compileExit = $null; testExit = $null; checks = 0; failures = 0
    nativeUnityExecution = $false; nativeShape = @(); members = @(); failure = $null
    fakeBoundaries = @('Unity objects/physics', 'ETG Reset/DieInAir', 'connection/position contract', 'Harmony engine/synthetic instructions')
    cleanup = 'NOT_RUN'
}
try {
    foreach ($name in 'Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') { Add-Type -Path (Join-Path $ParserDirectory $name) }
    Add-Type -Path $cecilPath
    $native = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($nativePath)
    try {
        $player = $native.MainModule.Types | Where-Object Name -eq 'PlayerController'
        foreach ($name in 'DelayedRoomReset', 'HandleResetAndRespawn_CR') {
            $iterator = @($player.NestedTypes | Where-Object { $_.Name.StartsWith("<$name>") })
            if ($iterator.Count -ne 1) { throw "ITERATOR_SHAPE: $name" }
            $body = $iterator[0].Methods | Where-Object Name -eq 'MoveNext'
            $resetSites = @(); $getterSites = @()
            for ($index = 0; $index -lt $body.Body.Instructions.Count; $index++) {
                $operand = $body.Body.Instructions[$index].Operand
                if ($operand -isnot [Mono.Cecil.MethodReference]) { continue }
                if ($operand.FullName -eq 'System.Void Dungeonator.RoomHandler::ResetPredefinedRoomLikeDarkSouls()') { $resetSites += $index }
                if ($operand.DeclaringType.Name -eq 'StaticReferenceManager' -and $operand.Name -eq 'get_AllProjectiles') { $getterSites += $index }
            }
            $fieldName = if ($name -eq 'DelayedRoomReset') { 'targetRoom' } else { 'roomToReset' }
            $roomField = @($iterator[0].Fields | Where-Object { $_.Name -eq $fieldName -and $_.FieldType.FullName -eq 'Dungeonator.RoomHandler' })
            $styleField = @($iterator[0].Fields | Where-Object { $_.Name -eq 'escapeStyle' -and $_.FieldType.FullName -eq 'PlayerController/EscapeSealedRoomStyle' })
            if ($resetSites.Count -ne 1 -or $getterSites.Count -ne 1 -or $resetSites[0] -ge $getterSites[0] -or
                $roomField.Count -ne 1 -or ($name -ne 'DelayedRoomReset' -and $styleField.Count -ne 1)) { throw "NATIVE_SITE_SHAPE: $name" }
            $result.nativeShape += [ordered]@{ iterator = $iterator[0].FullName; resetIndex = $resetSites[0]
                getterIndex = $getterSites[0]; roomField = $fieldName; exceptionBlocks = $body.Body.ExceptionHandlers.Count }
        }
    } finally { $native.Dispose() }
    $escape = [IO.File]::ReadAllText($escapePath)
    $effects = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($effectsPath)).GetRoot()
    $methods = foreach ($name in 'HostEscapeWorldHalf', 'HostRopeWorldHalf') {
        $nodes = @($effects.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name -and
                $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
        })
        if ($nodes.Count -ne 1) { throw "SOURCE_METHOD_SHAPE: $name" }
        $result.members += [ordered]@{ name = $name; start = $nodes[0].FullSpan.Start; length = $nodes[0].FullSpan.Length }
        $nodes[0].ToFullString()
    }
    $hooks = @($effects.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'InstallActiveItemHooks'
    })
    if ($hooks.Count -ne 1 -or -not $hooks[0].ToFullString().Contains('"DelayedRoomReset", "HandleResetAndRespawn_CR"') -or
        -not $hooks[0].ToFullString().Contains('harmony.Patch(AccessTools.EnumeratorMoveNext(')) { throw 'INSTALLER_WIRING_MISSING' }
    $memberText = $methods -join "`n"
    if ($NegativeControl -eq 'arrival') {
        $needle = 'if (!arrived) yield break;'
        $result.mutations = ([regex]::Matches($memberText, [regex]::Escape($needle))).Count
        if ($result.mutations -ne 2) { throw 'ARRIVAL_MUTATION_SHAPE' }
        $memberText = $memberText.Replace($needle, '')
    } elseif ($NegativeControl -eq 'rope-generation') {
        $needle = 'generation != activeItemAnswerGeneration'
        $result.mutations = ([regex]::Matches($memberText, [regex]::Escape($needle))).Count
        if ($result.mutations -ne 1) { throw 'ROPE_GENERATION_MUTATION_SHAPE' }
        $memberText = $memberText.Replace($needle, 'false')
        $memberText = $memberText.Replace('generation == activeItemAnswerGeneration', 'true')
    } elseif ($NegativeControl -ne 'none') {
        $needle = switch ($NegativeControl) {
            occupied { '&& position.GetAbsoluteRoom() == room' }
            projectiles { 'projectile.transform.position.GetAbsoluteRoom() == room' }
            beam { 'projectile.transform.position.GetAbsoluteRoom()' }
        }
        $replacement = switch ($NegativeControl) {
            occupied { '&& false' }
            projectiles { 'true' }
            beam { 'projectile.specRigidbody.UnitCenter.GetAbsoluteRoom()' }
        }
        $result.mutations = ([regex]::Matches($escape, [regex]::Escape($needle))).Count
        if ($result.mutations -ne 1) { throw 'WORLD_MUTATION_SHAPE' }
        $escape = $escape.Replace($needle, $replacement)
    }
    [IO.File]::WriteAllText($scratch[0], $escape, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($scratch[1], "using System;`nusing System.Collections;`nusing System.Collections.Generic;`nusing System.Collections.ObjectModel;`nusing Dungeonator;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$memberText`n} }", [Text.UTF8Encoding]::new($false))
    foreach ($phase in 'compile', 'test') {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = if ($phase -eq 'compile') { $compiler } else { $scratch[2] }
        $start.UseShellExecute = $false; $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
        if ($phase -eq 'compile') {
            foreach ($argument in @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', "-out:$($scratch[2])", $scratch[0], $scratch[1], $fixturePath)) {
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
            if ($NegativeControl -ne 'none' -and ($child.ExitCode -ne 1 -or $result.failures -eq 0 -or $text -notmatch '(?m)^FAIL ')) { throw 'NEGATIVE_CONTROL_NOT_BEHAVIOR_FAILURE' }
            if ($NegativeControl -eq 'rope-generation' -and $text -notmatch '(?m)^FAIL rope-invalidated-never-resets-0\r?$') {
                throw 'ROPE_GENERATION_NAMED_ASSERTION_MISSING'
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
            $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $result.cleanup = 'SCRATCH_REMOVED_LIGHT_RESULT_KEPT'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $json = $result | ConvertTo-Json -Depth 7
    [IO.File]::WriteAllText((Join-Path $output 'result.json'), $json, [Text.UTF8Encoding]::new($false))
    Write-Output $json
}
