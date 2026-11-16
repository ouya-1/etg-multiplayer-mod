#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$GameAssembly,
    [Parameter(Mandatory)][string]$HarmonyDirectory,
    [Parameter(Mandatory)][string]$ParserDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$source = [IO.Path]::GetFullPath($SourceDirectory)
$game = [IO.Path]::GetFullPath($GameAssembly)
$harmony = [IO.Path]::GetFullPath($HarmonyDirectory)
$parser = [IO.Path]::GetFullPath($ParserDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$productPath = Join-Path $source 'EtgMultiplayerChestRevival.cs'
$fixture = Join-Path $PSScriptRoot 'ChestBreakRewardTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$baseline = '2fc7b4e842a2b9f19dd7ee3c974685076b4c82db'
$dependencies = @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll')
foreach ($path in @($productPath, $fixture, $compiler, $game) +
    @($dependencies | ForEach-Object { Join-Path $harmony $_ }) +
    @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll' | ForEach-Object { Join-Path $parser $_ })) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING $path" }
}
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or
    [IO.Path]::GetDirectoryName($output) -ine $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'OUTPUT_MUST_BE_FRESH_DIRECT_TEMP_CHILD'
}

function Assert-PlainAncestors([string]$Path) {
    $cursor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $cursor) {
        if ($cursor.Exists -and ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_ANCESTOR $($cursor.FullName)"
        }
        $cursor = $cursor.Parent
    }
}

function Get-Projection([string]$Text, [string]$Label) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "SOURCE_SYNTAX_ERROR $Label" }
    $plugin = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($plugin.Count -ne 1) { throw "PLUGIN_SHAPE $Label" }
    $wanted = @('NativeCoopChestMode', 'CoopChestTranspiler', 'CoopChestModeTranspiler', 'CoopChestModeForChest',
        'CoopChestInitializationGameType', 'CoopChestGameType', 'CoopChestLivingPlayers',
        'CoopChestGlitchPartner', 'CoopChestGlitchGhost')
    if ($Label -eq 'candidate') { $wanted += 'ShouldSkipReplayedChestRewards' }
    $result = [Text.StringBuilder]::new("using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    foreach ($name in $wanted) {
        $matches = @($plugin[0].Members | Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -ne 1) { throw "SOURCE_MEMBER_NOT_UNIQUE ${Label}:$name" }
        [void]$result.AppendLine($matches[0].ToFullString())
    }
    [void]$result.AppendLine('} }')
    return $result.ToString()
}

Assert-PlainAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$result = [ordered]@{
    issue = 1171
    baseline = $baseline
    sourceDirectory = $source
    gameAssembly = $game
    harmonyDirectory = $harmony
    parserDirectory = $parser
    outputDirectory = $output
    status = 'INCOMPLETE'
    runs = @()
    nativeUnityExecution = $false
    gameAssemblyLoaded = $false
    fakeBoundaries = @('Chest presentation/loot/cleanup/stat bodies', 'Unity coroutines',
        'session flags', 'NPC source classification', 'transport', 'player callback reward effect')
    error = $null
    cleanup = 'NOT_ATTEMPTED'
}
Write-Output "OUTPUT=$output"
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $parser $name)
    }
    $currentText = [IO.File]::ReadAllText($productPath)
    $legacyText = (& git -C $project show "${baseline}:src/EtgMultiplayerChestRevival.cs") -join "`n"
    if ($LASTEXITCODE -ne 0 -or -not $legacyText) { throw 'BASELINE_SOURCE_UNAVAILABLE' }
    foreach ($name in $dependencies) {
        $destination = Join-Path $output $name
        $generated.Add($destination)
        Copy-Item -LiteralPath (Join-Path $harmony $name) -Destination $destination
    }
    foreach ($variant in @('candidate', 'baseline')) {
        $projection = Join-Path $output ($variant + '.cs')
        $executable = Join-Path $output ($variant + '.exe')
        $generated.Add($projection)
        $generated.Add($executable)
        $text = if ($variant -eq 'candidate') { $currentText } else { $legacyText }
        [IO.File]::WriteAllText($projection, (Get-Projection $text $variant), [Text.UTF8Encoding]::new($false))
        $run = [ordered]@{ variant = $variant; compileExit = $null; testExit = $null; summary = $null; failures = @() }
        $result.runs += $run
        foreach ($phase in @('compile', 'test')) {
            $start = [Diagnostics.ProcessStartInfo]::new()
            $start.FileName = if ($phase -eq 'compile') { $compiler } else { $executable }
            $start.WorkingDirectory = $output
            $start.UseShellExecute = $false
            $start.CreateNoWindow = $true
            $start.RedirectStandardOutput = $true
            $start.RedirectStandardError = $true
            $arguments = if ($phase -eq 'compile') {
                @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize+', '/debug-', '/target:exe',
                    "/out:$executable", '/reference:System.dll', '/reference:System.Core.dll',
                    ('/reference:' + (Join-Path $output '0Harmony.dll')),
                    ('/reference:' + (Join-Path $output 'Mono.Cecil.dll')), $projection, $fixture)
            } else { @($game) }
            foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }
            $child = [Diagnostics.Process]::new()
            $child.StartInfo = $start
            [void]$child.Start()
            $children.Add($child)
            $stdout = $child.StandardOutput.ReadToEndAsync()
            $stderr = $child.StandardError.ReadToEndAsync()
            $child.WaitForExit()
            $log = $stdout.Result + $stderr.Result
            [IO.File]::WriteAllText((Join-Path $output ($variant + '-' + $phase + '.log')), $log,
                [Text.UTF8Encoding]::new($false))
            Write-Output "$variant $phase exit=$($child.ExitCode)"
            Write-Output $log.TrimEnd()
            if ($phase -eq 'compile') {
                $run.compileExit = $child.ExitCode
                if ($child.ExitCode -ne 0) { throw "FIXTURE_COMPILE_FAILED $variant" }
                continue
            }
            $run.testExit = $child.ExitCode
            $summaries = [regex]::Matches($log, '(?m)^SUMMARY cases=(\d+) failures=(\d+) errors=(\d+) assertions=(\d+) nativeUnity=false\r?$')
            if ($summaries.Count -ne 1) { throw "SUMMARY_MISSING $variant" }
            $summary = $summaries[0]
            $run.summary = $summary.Value.TrimEnd()
            $caseLines = [regex]::Matches($log, '(?m)^(PASS|FAIL|ERROR) ([^ |\r\n]+)(?: \| ([^\r\n]+))?\r?$')
            $run.failures = @($caseLines | Where-Object { $_.Groups[1].Value -eq 'FAIL' } | ForEach-Object { $_.Value.TrimEnd() })
            $caseNames = @('native-il', 'host-shared', 'host-truth', 'host-replay', 'offline', 'no-plugin', 'client-unreplayed',
                'client-shared-ordinary', 'client-shared-truth', 'client-consumed', 'host-consumed',
                'client-revival', 'host-revival', 'client-personal', 'client-personal-truth', 'client-personal-revival-context')
            $actualNames = @($caseLines | ForEach-Object { $_.Groups[2].Value })
            if ([int]$summary.Groups[1].Value -ne $caseNames.Count -or [int]$summary.Groups[3].Value -ne 0 -or
                [int]$summary.Groups[2].Value -ne $run.failures.Count -or
                @(Compare-Object ($caseNames | Sort-Object) ($actualNames | Sort-Object) -CaseSensitive).Count) {
                throw "INCOMPLETE_OR_ERROR_RESULTS $variant"
            }
            if ($variant -eq 'candidate') {
                if ($child.ExitCode -ne 0 -or $run.failures.Count) { throw 'CANDIDATE_ASSERTIONS_FAILED' }
            } else {
                $expected = @('FAIL native-il | NATIVE_REWARD_GATE_MISSING',
                    'FAIL client-shared-ordinary | AUTONOMOUS_REWARD_EXECUTED GoldJunk reads=1',
                    'FAIL client-shared-truth | AUTONOMOUS_REWARD_EXECUTED GoldJunk reads=1')
                if ($child.ExitCode -ne 1 -or
                    @(Compare-Object ($expected | Sort-Object) ($run.failures | Sort-Object) -CaseSensitive).Count) {
                    throw 'BASELINE_DID_NOT_REPRODUCE_SPECIFIC_BEHAVIOR_FAILURES'
                }
            }
        }
    }
    $result.status = 'PASS'
} catch {
    $result.status = 'FAILED'
    $result.error = $_.Exception.Message
    throw
} finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'OUTPUT_ESCAPES_TEMP' }
        Assert-PlainAncestors $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        foreach ($child in $children) { if (-not $child.HasExited) { throw 'OWN_CHILD_STILL_RUNNING' } }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'SCRATCH_ESCAPES_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
        }
        foreach ($path in $generated) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        throw
    } finally {
        foreach ($child in $children) { $child.Dispose() }
        [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($result | ConvertTo-Json -Depth 8),
            [Text.UTF8Encoding]::new($false))
    }
}
