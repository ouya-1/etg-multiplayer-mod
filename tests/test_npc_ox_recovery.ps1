[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$DecompiledRoot,
    [ValidateSet('None', 'Capture', 'Restore', 'CaptureAndRestore')][string]$Mutation = 'None'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 with -NoProfile is required.' }
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (-not $DecompiledRoot) { $DecompiledRoot = Join-Path $game 'multiplayer_mod/decompiled' }
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
$output = Join-Path $tempRoot ('etgm-npc-ox-recovery-tests-' + [guid]::NewGuid().ToString('N'))
$scratch = Join-Path $output 'scratch'
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()

function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

function Read-Members([string]$Path, [string]$Type, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse error in ${Path}: $($errors[0])" }
    $root = $tree.GetRoot()
    $emitted = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq $Type -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($nodes.Count -ne 1) { throw "Expected one member: $Path $Type.$name; found $($nodes.Count)" }
        if ($emitted.Add($nodes[0].SpanStart)) { $nodes[0].ToFullString() }
    }
}

function Invoke-OwnedProcess([string]$Name, [string]$Executable, [string[]]$Arguments) {
    $parameters = @{
        FilePath = $Executable
        WorkingDirectory = $scratch
        WindowStyle = 'Hidden'
        PassThru = $true
        RedirectStandardOutput = (Join-Path $output ($Name + '.log'))
        RedirectStandardError = (Join-Path $output ($Name + '.err.log'))
    }
    if ($Arguments.Count) { $parameters.ArgumentList = $Arguments }
    $process = Start-Process @parameters
    $processes.Add($process)
    $waits = 0
    while (-not $process.WaitForExit(1000)) {
        $waits++
        if ($waits % 15 -eq 0) { Write-Host "NPC_OX_RECOVERY_WAIT stage=$Name seconds=$waits pid=$($process.Id)" }
    }
    return $process.ExitCode
}

Assert-NoReparse $tempRoot
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }
$null = New-Item -ItemType Directory -Path $scratch
$owner = (Get-Acl -LiteralPath $output).Owner
$result = [ordered]@{
    sourceDirectory = $source
    sourceHead = (& git -C $source rev-parse HEAD)
    fixtureDirectory = $PSScriptRoot
    outputDirectory = $output
    status = 'NOT_RUN'
    stage = 'extraction'
    compileExit = $null
    testExit = $null
    cases = $null
    checks = $null
    failures = $null
    infrastructure = $null
    compileErrors = @()
    compileWarnings = $null
    mutation = $Mutation
    mutatedStatements = @()
    negativeControl = $null
    cleanup = 'NOT_RUN'
    nativeUnity = $false
    windowPairing = $false
    boundaries = @(
        'Actual product Ox implementation, CaptureRecoveryInventory, inventory/equipment/pickup codecs, existing disk framing, RestoreClientJournalTransaction and CleanupClientRecoveryStage execute.'
        'Actual native RobotArmItem and RobotArmBalloonsItem sources, AcquirePuzzleItem, ClearPerLevelData, BasicInteractItemGiver Start/Interact and BalloonAttachmentDoer Initialize/OnDestroy execute against fixture Unity objects.'
        'Outer recovery snapshot ownership, receipt predicates/renewal, ordinary equipment ApplyRecoveryInventory, wallet/NPC install and preparation are controlled fixture boundaries. No real recovery handshake, journal payload codec or filesystem journal write executes.'
        'Old disk input uses an independently written legacy 46-byte inventory payload in the unchanged product kind-2 file framing. It is not an archived personal save.'
        'Unity object creation, delayed Start scheduling, scenes, icons, rendering, physics and the resource database are fixtures. No installed game assembly executes.'
        'Regenerated ground, giver and enemy sources are fixture inputs. Actual floor generation, enemy death/redrop, first dynamic balloon distribution and post-combination world history are not proven.'
        'Native Pickup effects are counted during initial holding setup; combination is a throwing boundary. Recovery must not re-enter either operation.'
        'Mutation changes only the extracted product capture OR and/or same-floor restore call in scratch. It does not select a historical revision or modify fixture expectations.'
    )
}
$failure = $null
Write-Output "NPC_OX_RECOVERY_OUTPUT=$output"
try {
    $roslyn = Join-Path $game 'multiplayer_mod/tools/sync_audit/bin/Debug/net8.0'
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $roslyn $assembly)
    }
    $productMembers = [ordered]@{
        'EtgMultiplayerRecoveryState.cs' = @(
            'MaxRecoveryBytes', 'RecoveryMagic', 'RecoveryFormat', 'HostCheckpointFormat', 'ClientJournalFormat',
            'RecoveryEquipment', 'RecoveryInventory', 'CaptureRecoveryEquipment', 'CaptureRecoveryInventory',
            'RequireRecovery', 'ValidateRecoveryInventory', 'WriteRecoveryEquipment', 'ReadRecoveryEquipment',
            'EncodeRecoveryInventory', 'DecodeRecoveryInventory', 'PackRecoveryFile', 'UnpackRecoveryFile'
        )
        'EtgMultiplayerPickupState.cs' = @(
            'MaxPickupStateBytes', 'PickupStateMinimum', 'PickupState', 'EncodePickupState', 'DecodePickupState'
        )
        'EtgMultiplayerRecoveryCommit.cs' = @('RestoreClientJournalTransaction', 'CleanupClientRecoveryStage')
        'EtgMultiplayerNpcInteraction.cs' = @('NpcGiverPicked', 'NpcGiverRoom')
    }
    $imports = 'using System; using System.Collections.Generic; using System.IO; using System.Text; using System.Reflection; using System.Security.Cryptography; using UnityEngine; using HarmonyLib;'
    $product = [Text.StringBuilder]::new()
    $null = $product.AppendLine($imports + ' namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $productMembers.Keys) {
        foreach ($member in (Read-Members (Join-Path $source ('src/' + $file)) 'EtgMultiplayerPlugin' $productMembers[$file])) {
            $null = $product.AppendLine($member)
        }
    }
    $null = $product.AppendLine('}}')
    $productText = $product.ToString()
    $mutations = @()
    if ($Mutation -in @('Capture', 'CaptureAndRestore')) { $mutations += 'result.flags |= CaptureNpcOxItems(player);' }
    if ($Mutation -in @('Restore', 'CaptureAndRestore')) { $mutations += 'RestoreNpcOxItems(restore);' }
    foreach ($statement in $mutations) {
        if ([regex]::Matches($productText, [regex]::Escape($statement)).Count -ne 1) {
            throw "Mutation statement is not unique: $statement"
        }
        $productText = $productText.Replace($statement, '')
    }
    $result.mutatedStatements = $mutations
    [IO.File]::WriteAllText((Join-Path $scratch 'ProductMembers.cs'), $productText)
    Copy-Item -LiteralPath (Join-Path $source 'src/EtgMultiplayerNpcOxRecovery.cs') -Destination $scratch
    . (Join-Path $PSScriptRoot 'RecoveryScenesFixture.ps1')
    [IO.File]::WriteAllText((Join-Path $scratch 'RecoveryScenes.cs'), (Read-RecoveryScenesFixture $source))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcOxRecoveryTests.cs') -Destination $scratch
    foreach ($file in @('RobotArmItem.cs', 'RobotArmBalloonsItem.cs')) {
        Copy-Item -LiteralPath (Join-Path $decompiled $file) -Destination $scratch
    }
    $nativeMembers = [ordered]@{
        'PlayerController' = @('AcquirePuzzleItem', 'ClearPerLevelData')
        'BasicInteractItemGiver' = @('pickupIdToGive', 'flagToSetOnAcquisition', 'destroyThisOnAcquisition', 'm_pickedUp', 'm_room', 'Start', 'Interact')
        'BalloonAttachmentDoer' = @('AttachTarget', 'm_currentOffset', 'm_mesh', 'm_vertices', 'm_sprite', 'm_stringFilter', 'Initialize', 'OnDestroy')
    }
    $native = [Text.StringBuilder]::new()
    $null = $native.AppendLine('using System; using UnityEngine; using Dungeonator; using Object = UnityEngine.Object;')
    foreach ($type in $nativeMembers.Keys) {
        $null = $native.AppendLine("public partial class $type {")
        foreach ($member in (Read-Members (Join-Path $decompiled ($type + '.cs')) $type $nativeMembers[$type])) {
            $null = $native.AppendLine($member)
        }
        $null = $native.AppendLine('}')
    }
    [IO.File]::WriteAllText((Join-Path $scratch 'NativeMembers.cs'), $native.ToString())
    $result.productMembers = $productMembers
    $result.nativeMembers = $nativeMembers
    $core = Join-Path $game 'BepInEx/core'
    foreach ($library in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $library) -Destination $scratch
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $scratch 'NpcOxRecoveryTests.exe'
    $arguments = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/target:exe', '/optimize-',
        ('/out:"{0}"' -f $executable), ('/reference:"{0}"' -f (Join-Path $scratch '0Harmony.dll')))
    $arguments += @(Get-ChildItem -LiteralPath $scratch -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { '"{0}"' -f $_.FullName })
    $result.stage = 'compile'
    $result.compileExit = Invoke-OwnedProcess 'compile' $compiler $arguments
    $compileLog = [IO.File]::ReadAllText((Join-Path $output 'compile.log')) + [IO.File]::ReadAllText((Join-Path $output 'compile.err.log'))
    $result.compileErrors = @([regex]::Matches($compileLog, '(?m)^.*error CS[0-9]+:.*$') | ForEach-Object Value)
    $result.compileWarnings = [regex]::Matches($compileLog, 'warning CS[0-9]+:').Count
    if ($result.compileExit -ne 0) {
        $result.status = 'COMPILE_FAILED'
        Write-Output $compileLog
        throw "Fixture compilation failed: $output/compile.log"
    }
    $result.stage = 'run'
    $result.testExit = Invoke-OwnedProcess 'run' $executable @()
    $runLog = [IO.File]::ReadAllText((Join-Path $output 'run.log'))
    Write-Output $runLog
    $summary = [regex]::Match($runLog, 'NPC-OX-RECOVERY cases=(\d+) checks=(\d+) failures=(\d+) infrastructure=(\d+)')
    if (-not $summary.Success) { throw "Missing test summary: $output/run.log" }
    $result.cases = [int]$summary.Groups[1].Value
    $result.checks = [int]$summary.Groups[2].Value
    $result.failures = [int]$summary.Groups[3].Value
    $result.infrastructure = [int]$summary.Groups[4].Value
    $result.status = if ($result.infrastructure -ne 0 -or $result.testExit -gt 1) { 'INFRA_FAILED' }
        elseif ($result.testExit -eq 1 -or $result.failures -gt 0) { 'FAILED' } else { 'PASSED' }
    if ($Mutation -ne 'None') {
        $expected = @()
        foreach ($kind in @('arm', 'balloon')) {
            if ($Mutation -in @('Capture', 'CaptureAndRestore')) {
                $expected += "FAIL $kind native holding restart: real capture observes native additionalItems"
            }
            $expected += "FAIL $kind native holding restart: same-floor new player regains only the saved item"
        }
        $missing = @($expected | Where-Object { -not $runLog.Contains($_) })
        $result.negativeControl = [ordered]@{
            expectedFailures = $expected
            missingFailures = $missing
            confirmed = ($result.compileExit -eq 0 -and $result.testExit -eq 1 -and
                $result.infrastructure -eq 0 -and $result.failures -gt 0 -and $missing.Count -eq 0)
        }
        if (-not $result.negativeControl.confirmed) { throw 'NEGATIVE_CONTROL_NOT_BEHAVIORAL' }
    }
} catch {
    $failure = $_
    if ($result.status -eq 'NOT_RUN') { $result.status = 'INFRA_FAILED' }
    $result.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "Owned process still active: $($process.Id)" }
        }
        $target = [IO.Path]::GetFullPath($scratch)
        if ([IO.Path]::GetDirectoryName($target) -ne $output -or [IO.Path]::GetFileName($target) -ne 'scratch' -or
            [IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw "Cleanup target outside owned output: $target" }
        Assert-NoReparse $target
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        foreach ($entry in Get-ChildItem -LiteralPath $target -Recurse -Force) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse descendant: $($entry.FullName)" }
        }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if ($consumers.Count) { throw 'Output still has a live consumer.' }
        Remove-Item -LiteralPath $target -Recurse -Force
        $result.cleanup = 'REMOVED_SCRATCH'
    } catch {
        $result.cleanup = 'BLOCKED'
        $result.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_OX_RECOVERY_RESULT=$output/result.json status=$($result.status) cleanup=$($result.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($result.status -ne 'PASSED') { exit $(if ($result.testExit -gt 0) { $result.testExit } else { 1 }) }
