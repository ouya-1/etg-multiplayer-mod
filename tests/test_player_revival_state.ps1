#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-player-revival-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$common = & git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir
if ($LASTEXITCODE -ne 0) { throw 'Cannot locate the shared Git directory.' }
$repository = Split-Path -Parent $common
$game = Split-Path -Parent $repository
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$core = Join-Path $game 'BepInEx/core'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$fixture = Join-Path $PSScriptRoot 'PlayerRevivalStateTests.cs'
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\', '/')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot) { throw 'OutputDirectory must be a direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'OutputDirectory must be fresh.' }

function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse point in output ancestry: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

Assert-NoReparse $output
$selections = [ordered]@{
    'EtgMultiplayerLifecycle.cs' = @('CoopLife', 'ProtectCoopPlayer', 'ApplyLocalDowning',
        'ApplyCoopDowningNative', 'ValidateCoopNative', 'CoopHideRenderers', 'ClearCoopGunHideKey',
        'RestoreCoopPlayer', 'RestoreCoopPlayerNative', 'RecoverCoopPitFall', 'RestoreCoopStatusLayer',
        'ApplyLocalCoopRevival', 'HandleCoopLife', 'LifeIsDown')
    'EtgMultiplayerReconnect.cs' = @('ProtectForRecovery', 'ReleaseRecoveryProtection', 'RecoveryInput')
    'EtgMultiplayerIdentity.cs' = @('ReadParticipantId')
    'EtgMultiplayerGhostForm.cs' = @('GhostPitRespawnTranspiler')
    'EtgMultiplayerGhostExploration.cs' = @('IsNetworkGhost')
    'EtgMultiplayerHeroSacrifice.cs' = @('CoopRevivalKind')
}
$libraries = @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll')
foreach ($path in @($compiler, $fixture, $native) + @($selections.Keys | ForEach-Object { Join-Path $source $_ }) +
    @($libraries | ForEach-Object { Join-Path $core $_ })) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" }
}
$head = & git -C $source rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot read candidate HEAD.' }
$selectedChanges = @(& git -C $source diff HEAD --name-only -- @($selections.Keys))
if ($LASTEXITCODE -ne 0) { throw 'Cannot read selected candidate differences.' }
$result = [ordered]@{
    status = 'NOT_RUN'; issues = @(1213, 1218, 1212); sourceDirectory = $source; sourceHead = $head
    sourceMode = 'WORKTREE_FILES'; selectedSourceChanges = $selectedChanges; repository = $repository; gameDirectory = $game
    compileExit = $null; testExit = $null; checks = 0; failures = @(); errors = @(); extracted = @()
    cleanup = 'NOT_RUN'; nativeUnityExecution = $false; executionRole = 'TO_BE_REPORTED_BY_CALLER'; window = 'NOT_USED'
    boundaries = @(
        'Roslyn extracts complete unmodified product members, including downing, HandleCoopLife, receipt consumption, both protection owners, RestoreCoopPlayer/Native, status and pit recovery.'
        'Packet bytes are fixture inputs. LocalVitalsReady is a controlled readiness endpoint; no Steam, outer transport dispatch, timeout clock or recovery handshake runs.'
        'Unity objects, physics, renderer switches, room selection, health and native event dispatch are explicit stateful endpoints. Real RecoverCoopPitFall executes against these endpoints.'
        'Smoke and box owners are minimal event/subscription models checked against read-only native Cecil IL. Native item coroutines, audio, materials and pixels do not execute.'
        'Other revival kinds, coroutine scheduling and host ObserveCoopVitals throw if reached. Boss/chest cleanup, corpse, shots, exploration and trace callbacks are counted endpoints.'
        'Real GhostPitRespawnTranspiler transforms a controlled instruction stream; the complete emitted conditional-return segment and real IsNetworkGhost execute in a DynamicMethod. Cecil separately verifies actual FallDownCR pitfall writes and PitRespawn damage-before-renderer-cleanup. No native iterator or Harmony patch is executed.'
        'A result of BEHAVIOR_FAILED with compileExit=0/testExit=1 is a business regression; compile or fixture exceptions are INFRA_FAILED and are never accepted as negative controls.'
    )
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$exitCode = 2
Write-Output "PLAYER_REVIVAL_OUTPUT=$output"

function Invoke-Child([string]$Executable, [string[]]$Arguments, [string]$Name) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = $output
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $child = [Diagnostics.Process]::new()
    $child.StartInfo = $start
    if (-not $child.Start()) { throw "Failed to start $Name" }
    $processes.Add($child)
    $stdout = $child.StandardOutput.ReadToEndAsync()
    $stderr = $child.StandardError.ReadToEndAsync()
    if (-not $child.WaitForExit(30000)) { $child.Kill($true); $child.WaitForExit(); throw "Timeout: $Name" }
    $text = $stdout.GetAwaiter().GetResult()
    $errorText = $stderr.GetAwaiter().GetResult()
    [IO.File]::WriteAllText((Join-Path $output "$Name.log"), $text)
    [IO.File]::WriteAllText((Join-Path $output "$Name.err.log"), $errorText)
    return [pscustomobject]@{ exitCode = $child.ExitCode; text = $text; stderr = $errorText }
}

try {
    foreach ($library in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $library)
    }
    $members = [Collections.Generic.List[string]]::new()
    $external = ''
    foreach ($file in $selections.Keys) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source $file)))
        if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Source parse error: $file" }
        $nodes = @($tree.GetRoot().DescendantNodes())
        $ownerClass = @($nodes | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
        if ($ownerClass.Count -ne 1) { throw "Ambiguous plugin class: $file" }
        if ($file -eq 'EtgMultiplayerLifecycle.cs') {
            foreach ($constant in @($ownerClass[0].Members | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ValueText -ccontains 'const'
            })) { $members.Add($constant.ToFullString()) }
        }
        foreach ($name in $selections[$file]) {
            $matches = @($nodes | Where-Object {
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]) -and
                (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                        $_.Declaration.Variables.Identifier.ValueText -ccontains $name)) -and
                ($name -eq 'CoopRevivalKind' -or $_.Parent -eq $ownerClass[0])
            })
            if ($matches.Count -ne 1) { throw "Expected one complete member: $file/$name" }
            if ($name -eq 'CoopRevivalKind') { $external = $matches[0].ToFullString() }
            else { $members.Add($matches[0].ToFullString()) }
            $result.extracted += @{ file = $file; member = $name; line = $tree.GetLineSpan($matches[0].Span).StartLinePosition.Line + 1 }
        }
    }
    $external += & "$PSScriptRoot/extract_envelope_guid.ps1" ([IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerProtocol.cs')))
    $productPath = Join-Path $output 'PlayerRevivalProduct.cs'
    $executable = Join-Path $output 'PlayerRevivalStateTests.exe'
    $scratch.Add($productPath)
    $scratch.Add($executable)
    $imports = 'using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using Dungeonator; using HarmonyLib; using UnityEngine;'
    [IO.File]::WriteAllText($productPath, $imports + "`nnamespace EtgMultiplayer {`n" + $external +
        "`npublic partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n} }")
    foreach ($library in $libraries) {
        $destination = Join-Path $output $library
        $scratch.Add($destination)
        Copy-Item -LiteralPath (Join-Path $core $library) -Destination $destination
    }
    $compiled = Invoke-Child $compiler @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        '/reference:System.dll', '/reference:System.Core.dll', "/reference:$output/0Harmony.dll",
        "/reference:$output/Mono.Cecil.dll", "/out:$executable", $productPath, $fixture) 'compile'
    $result.compileExit = $compiled.exitCode
    if ($compiled.exitCode -ne 0) { throw 'Compilation failed; see compile.log. This is not business failure evidence.' }
    $ran = Invoke-Child $executable @($native) 'test'
    $result.testExit = $ran.exitCode
    Write-Output $ran.text
    $result.failures = @($ran.text -split '\r?\n' | Where-Object { $_.StartsWith('FAIL ') })
    $result.errors = @($ran.text -split '\r?\n' | Where-Object { $_.StartsWith('ERROR ') })
    $summary = [regex]::Matches($ran.text, '(?m)^PLAYER-REVIVAL checks=(\d+) failures=(\d+) errors=(\d+)\r?$')
    if ($summary.Count -ne 1 -or $result.errors.Count -gt 0 -or $ran.stderr -or $ran.exitCode -notin @(0, 1)) {
        throw 'Fixture execution error; not business failure evidence.'
    }
    $result.checks = [int]$summary[0].Groups[1].Value
    if ($result.checks -eq 0 -or [int]$summary[0].Groups[2].Value -ne $result.failures.Count -or
        [int]$summary[0].Groups[3].Value -ne 0 -or (($ran.exitCode -eq 0) -ne ($result.failures.Count -eq 0))) {
        throw 'Inconsistent behavior results.'
    }
    $exitCode = $ran.exitCode
    $result.status = if ($exitCode -eq 0) { 'PASS_SCOPED_CLR_AND_STATIC_IL' } else { 'BEHAVIOR_FAILED' }
} catch {
    $result.status = 'INFRA_FAILED'
    $result.error = $_.Exception.Message
    $exitCode = 2
} finally {
    try {
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output ownership changed.' }
        foreach ($child in $processes) { if (-not $child.HasExited) { throw 'Owned child is still active.' } }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
                ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)))
        })
        if ($consumers.Count) { throw 'An active process references the output.' }
        foreach ($path in $scratch) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $output) { throw 'Cleanup target is outside owned TEMP output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            Assert-NoReparse $absolute
            if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw "Scratch ownership changed: $absolute" }
            Remove-Item -LiteralPath $absolute -Force
        }
        $result.cleanup = 'GENERATED_SOURCE_EXE_DEPENDENCIES_REMOVED_LOGS_RETAINED'
    } catch {
        $result.cleanup = 'BLOCKED'
        $result.cleanupError = $_.Exception.Message
        $exitCode = 2
    }
    foreach ($child in $processes) { $child.Dispose() }
    $result.runnerExit = $exitCode
    [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($result | ConvertTo-Json -Depth 6))
}
Write-Output "PLAYER_REVIVAL_RESULT=$output/result.json status=$($result.status) cleanup=$($result.cleanup)"
exit $exitCode
