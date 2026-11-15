#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'missing-fallback', 'allow-client', 'allow-without-pending', 'wrong-checkpoint-character',
        'wrong-prefab', 'active-selection', 'leak-selection', 'charge-existing', 'duplicate-selection')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerHostContinuation.cs')) {
    $SourceDirectory = Join-Path $SourceDirectory 'src'
}
if (-not $DecompiledDirectory) { $DecompiledDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}

function Read-Class([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($classes.Count -ne 1) { throw "Class missing or ambiguous: $Path $Name" }
    return $classes[0]
}

function Read-Member($Class, [string]$Name) {
    $members = @($Class.Members | Where-Object { $_.Identifier.ValueText -ceq $Name })
    if ($members.Count -ne 1) { throw "Member missing or ambiguous: $Name" }
    return $members[0].ToString()
}

function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) {
        throw "Negative control target missing or ambiguous: $NegativeControl"
    }
    return $Text.Replace($Before, $After)
}

function Assert-NoReparseAncestors([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

$hostClass = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerHostContinuation.cs') 'EtgMultiplayerPlugin'
$reconnectClass = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerReconnect.cs') 'EtgMultiplayerPlugin'
$members = [ordered]@{
    SelectCheckpointCharacter = (Read-Member $hostClass 'SelectCheckpointCharacter')
    StartRecoveryCharacterSelection = (Read-Member $reconnectClass 'StartRecoveryCharacterSelection')
}
$mutations = @{
    'missing-fallback' = @('SelectCheckpointCharacter', 'if (character != (byte)PlayableCharacters.Gunslinger', 'if (true || character != (byte)PlayableCharacters.Gunslinger')
    'allow-client' = @('SelectCheckpointCharacter', '|| IsClient', '')
    'allow-without-pending' = @('SelectCheckpointCharacter', '|| !hostContinuationPending', '')
    'wrong-checkpoint-character' = @('SelectCheckpointCharacter', '|| continuingHostCheckpoint.players[0].inventory.character != character', '')
    'wrong-prefab' = @('SelectCheckpointCharacter', 'saved.CharacterPrefabPath = path;', 'saved.CharacterPrefabPath = "PlayerRogue";')
    'active-selection' = @('SelectCheckpointCharacter', 'selection.SetActive(false);', ';')
    'leak-selection' = @('SelectCheckpointCharacter', 'UnityEngine.Object.Destroy(selection);', ';')
    'charge-existing' = @('StartRecoveryCharacterSelection', 'saved.IsEevee = saved.IsGunslinger = false;', ';')
    'duplicate-selection' = @('SelectCheckpointCharacter', '|| GameManager.Instance.PrimaryPlayer != null', '')
}
if ($NegativeControl -ne 'none') {
    $mutation = $mutations[$NegativeControl]
    $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2]
}
$generated = @'
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@
$generated += ($members.Values -join "`n") + "`n}}`n"
$nativeMembers = [ordered]@{
    Foyer = @('OnSelectedCharacter', 'HandleInputDelay', 'PlayerCharacterChanged')
    FoyerCharacterSelectFlag = @('PrerequisitesFulfilled', 'OnSelectedCharacterCallback')
    GameManager = @('PlayerPrefabForNewGame')
}
foreach ($name in $nativeMembers.Keys) {
    $nativeClass = Read-Class (Join-Path $DecompiledDirectory ($name + '.cs')) $name
    $generated += 'public partial class ' + $name + " {`n"
    foreach ($member in $nativeMembers[$name]) {
        $text = Read-Member $nativeClass $member
        $text = $text -replace '\b(value|manualControl|deparent):\s*', ''
        $generated += $text + "`n"
    }
    $generated += "}`n"
}
$generated += [IO.File]::ReadAllText((Join-Path $DecompiledDirectory 'PlayableCharacters.cs'))

Write-Output "GUNSLINGER_CHECKPOINT_OUTPUT=$output"
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generatedPath = Join-Path $output 'GunslingerCheckpointSelectionMembers.cs'
$executable = Join-Path $output 'GunslingerCheckpointSelectionTests.exe'
$scratch = @($generatedPath, $executable)
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1054; negativeControl = $NegativeControl
    sourceDirectory = $SourceDirectory; decompiledDirectory = [IO.Path]::GetFullPath($DecompiledDirectory)
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    nativeUnityExecution = $false; gameAssemblyLoaded = $false; realHarmony = $false
    boundary = 'Complete product SelectCheckpointCharacter and StartRecoveryCharacterSelection; complete decompiled Foyer.OnSelectedCharacter, HandleInputDelay, PlayerCharacterChanged, FoyerCharacterSelectFlag.PrerequisitesFulfilled/OnSelectedCharacterCallback, GameManager.PlayerPrefabForNewGame and PlayableCharacters are extracted. Named argument labels are removed without changing argument order. Unity lifecycle, resources, input/UI/physics, BeginNewSession internals and character path lookup are stand-ins. Fixture setup models removal and callback registration of prerequisite-rejected flags; native SetUpCharacterCallbacks is not executed. Authenticated host continuation admission is a supplied precondition; full Begin/TickHostContinuation, inventory restore, generation, timing and game execution are not covered.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')", "/out:$executable", $generatedPath,
        (Join-Path $PSScriptRoot 'GunslingerCheckpointSelectionTests.cs'))
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $testOutput = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $result.checks = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testOutput | Where-Object { $_ -match '^FAIL ' })
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count -ne 0) {
            throw 'Checkpoint selection baseline failed; see test.log.'
        }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        if ($result.testExit -ne 1 -or $result.failures.Count -eq 0) {
            throw 'Negative control did not produce a business assertion failure; see test.log.'
        }
        $result.status = 'EXPECTED_BUSINESS_REJECTION'
    }
}
catch { $result.status = 'FAIL'; $result.failure = $_.Exception.Message; throw }
finally {
    $canWriteResult = $false
    try {
        Assert-NoReparseAncestors $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $canWriteResult = $true
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in $scratch) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ne $output) { throw "Scratch outside output: $path" }
            Assert-NoReparseAncestors $absolute
            if (Test-Path -LiteralPath $absolute) {
                if ((Get-Item -LiteralPath $absolute -Force).PSIsContainer) { throw "Scratch is a directory: $absolute" }
                if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw "Scratch owner changed: $absolute" }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'DELETED_SCRATCH_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        if ($canWriteResult) { $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8 }
        else { $result | ConvertTo-Json -Depth 5 | Write-Output }
    }
}
