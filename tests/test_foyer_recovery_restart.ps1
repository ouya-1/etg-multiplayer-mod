#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'host-checkpoint-retained', 'peer-recovery-retained', 'client-journal-retained',
        'client-continuation-retained', 'restore-attempts-retained', 'skip-entry-retirement', 'skip-packet-retirement',
        'double-foyer-coop', 'double-leave-coop', 'exclusive-gate-bypass', 'admission-gate-bypass',
        'prepare-work-bypass', 'prepare-admission-bypass', 'wrong-character', 'locked-gunslinger',
        'native-target', 'skip-leave-reset')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerRestart.cs')) {
    $SourceDirectory = Join-Path $SourceDirectory 'src'
}
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function Read-Type([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($types.Count -ne 1) { throw "Type missing or ambiguous: $Path $Name" }
    return $types[0]
}
function Read-Member($Type, [string]$Name) {
    $members = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "Member missing or ambiguous: $Name" }
    return $members[0]
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) {
        throw "Mutation target missing or ambiguous: $NegativeControl"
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

$members = [ordered]@{}
$specifications = [ordered]@{
    EtgMultiplayerRestart = @('ResetFoyerRestartSession', 'RestartToFoyer', 'TickFoyerRestartRelay',
        'HandleRestartFoyerPacket', 'TickFoyerRestart', 'TickFoyerRecoveryCharacter', 'EnterFoyerRestart')
    EtgMultiplayerFoyerLobby = @('LocalFoyerReady', 'ConnectedLobbyMembers', 'LobbyAdmissionsClear',
        'LobbyCharactersKnown', 'ResetFoyerLobby', 'RetireFoyerLobby', 'NoteLobbyEvent', 'NoteMemberMaskChange',
        'UpdateLobbyHolds', 'ReleaseLobbyHold', 'ResetLobbyReadiness', 'CollectLobbyCharacterMask',
        'FirstConflictSlot', 'SetOwnLobbyReady', 'CancelLobbyStart', 'RequestLobbyStart', 'LobbyExclusiveWorkClear',
        'LobbyBindingsValid', 'LobbyMissingMembers', 'TickFoyerLobby')
    EtgMultiplayerFoyerGate = @('IsMainFoyerDoor', 'FoyerAssemblyPoint', 'ObserveFoyerSlot', 'FoyerAssemblyMask')
    EtgMultiplayerHostContinuation = @('ResetClientHostContinuation', 'SelectCheckpointCharacter')
    EtgMultiplayerReconnect = @('RecoveredCharacterFlag', 'SelectRecoveredCharacter', 'StartRecoveryCharacterSelection',
        'ClearClientInventoryPreparation', 'ReleaseRecoveryProtection')
    EtgMultiplayerIdentity = @('ParticipantForSlot')
    EtgMultiplayerCombat = @('ResetCombatSession')
    EtgMultiplayerLifecycle = @('ResetCoopSession', 'CoopQuickRestartPrefix')
    EtgMultiplayerMod = @('ResetLocalSessionState')
    EtgMultiplayerMenu = @('LeaveMultiplayerToMainMenu')
}
$types = @{}
foreach ($file in $specifications.Keys) {
    $type = Read-Type (Join-Path $SourceDirectory ($file + '.cs')) 'EtgMultiplayerPlugin'
    $types[$file] = $type
    foreach ($name in $specifications[$file]) { $members[$name] = (Read-Member $type $name).ToString() }
}
$restartType = $types['EtgMultiplayerRestart']
foreach ($field in @($restartType.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })) {
    $members[$field.Declaration.Variables[0].Identifier.ValueText] = $field.ToString()
}
$retirement = @($restartType.Members | Where-Object { $_.Identifier.ValueText -ceq 'RetireFoyerRecovery' })
if ($retirement.Count -gt 1) { throw 'Ambiguous RetireFoyerRecovery.' }
if ($retirement.Count -eq 1) { $members['RetireFoyerRecovery'] = $retirement[0].ToString() }
$sessionRetirement = @($restartType.Members | Where-Object { $_.Identifier.ValueText -ceq 'RetireSessionRecovery' })
if ($sessionRetirement.Count -gt 1) { throw 'Ambiguous RetireSessionRecovery.' }
if ($sessionRetirement.Count -eq 1) { $members['RetireSessionRecovery'] = $sessionRetirement[0].ToString() }
$recoveryTail = if ($sessionRetirement.Count -eq 1) { 'RetireSessionRecovery' } else { 'RetireFoyerRecovery' }
$installer = Read-Member $types['EtgMultiplayerLifecycle'] 'InstallLifecycleHooks'
$patch = @($installer.Body.Statements | Where-Object { $_.ToString().Contains('GetMethod("QuickRestart", all)') })
if ($patch.Count -ne 1) { throw 'Native QuickRestart hook missing or ambiguous.' }
$members['InstallFoyerRestartFixture'] = 'private static void InstallFoyerRestartFixture(Harmony harmony) {' +
    'BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;' + $patch[0].ToString() + '}'

$mutations = @{
    'host-checkpoint-retained' = @($recoveryTail, 'continuingHostCheckpoint = null;', ';', 'host recovery retired host')
    'peer-recovery-retained' = @($recoveryTail, 'peer.recoveryRequired = false;', ';', 'peer recovery retired host')
    'client-journal-retained' = @($recoveryTail, 'pendingClientJournal = null;', ';', 'client journal retired client')
    'client-continuation-retained' = @($recoveryTail, 'ResetClientHostContinuation();', ';', 'client host continuation retired client')
    'restore-attempts-retained' = @($recoveryTail, 'checkpointNativeRestores.Clear();', ';', 'old restore attempts retired host')
    'skip-entry-retirement' = @('EnterFoyerRestart', 'RetireFoyerRecovery();', ';', 'host recovery retired host')
    'skip-packet-retirement' = @('HandleRestartFoyerPacket', 'RetireFoyerRecovery();', ';', 'no-player return retires recovery before character selection client')
    'double-foyer-coop' = @('EnterFoyerRestart', 'ResetCombatSession();', 'ResetCoopSession(); ResetCombatSession();', 'foyer ResetCoopSession executes once')
    'double-leave-coop' = @('ResetLocalSessionState', 'ResetCombatSession();', 'ResetCoopSession(); ResetCombatSession();', 'leave ResetCoopSession executes once')
    'prepare-work-bypass' = @('RequestLobbyStart', '&& LobbyExclusiveWorkClear()', '', 'exclusive in-flight work blocks prepare 0')
    'prepare-admission-bypass' = @('RequestLobbyStart', '&& LobbyAdmissionsClear()', '', 'admission work blocks prepare 0')
    'wrong-character' = @('TickFoyerRecoveryCharacter', 'byte character = foyerRecoveryCharacter;', 'byte character = (byte)PlayableCharacters.Robot;', 'real selector commits retained character only')
    'locked-gunslinger' = @('TickFoyerRecoveryCharacter', 'character = (byte)PlayableCharacters.Eevee;', 'character = (byte)PlayableCharacters.Gunslinger;', 'real selector commits retained character only')
    'native-target' = @('EnterFoyerRestart', 'gm.TargetQuickRestartLevel = 0;', 'gm.TargetQuickRestartLevel = 1;', 'Harmony native request enters real host coordinated foyer return once')
    'skip-leave-reset' = @('LeaveMultiplayerToMainMenu', 'ResetLocalSessionState();', ';', 'leave ResetCoopSession executes once')
}
$expectedFailure = ''
if ($mutations.ContainsKey($NegativeControl)) {
    $mutation = $mutations[$NegativeControl]
    if (-not $members.Contains($mutation[0])) { throw "Mutation requires candidate method: $($mutation[0])" }
    $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2]
    $expectedFailure = $mutation[3]
}
if ($NegativeControl -eq 'exclusive-gate-bypass') {
    $members['LobbyExclusiveWorkClear'] = 'private bool LobbyExclusiveWorkClear() { return true; }'
    $expectedFailure = 'exclusive in-flight work blocks actual gate 0'
}
if ($NegativeControl -eq 'admission-gate-bypass') {
    $members['LobbyAdmissionsClear'] = 'private bool LobbyAdmissionsClear() { return true; }'
    $expectedFailure = 'admission work blocks actual gate 0'
}
foreach ($name in @('ResetCoopSession', 'ResetCombatSession')) {
    $members[$name] = '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' + $members[$name]
}
$generated = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@
$generated += ($members.Values -join "`n") + "`n}}`n"

Write-Output "FOYER_RECOVERY_RESTART_OUTPUT=$output"
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$generatedPath = Join-Path $output 'FoyerRecoveryRestartSourceMembers.cs'
$executable = Join-Path $output 'FoyerRecoveryRestartTests.exe'
$scratch = @($generatedPath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1072; negativeControl = $NegativeControl; expectedFailure = $expectedFailure
    sourceDirectory = $SourceDirectory; candidateRetirementPresent = ($retirement.Count -eq 1)
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    cleanupFiles = @($scratch | ForEach-Object { [IO.Path]::GetFileName($_) })
    nativeUnityExecution = $false; gameAssemblyLoaded = $false; realHarmony = $true; windowPairing = 'NOT_USED'
    extractionBoundary = 'Recovery selection cache fields and lobby masks preserve product state. Equipment-statistic, signal and coalescer collections provide Clear endpoints only. Heart/sequential-Past resets and durable recovery flushing are external stubs; these services are not accepted by this suite.'
    boundary = 'Full product methods execute: restart packet/host request/tick/EnterFoyerRestart, retirement when present, recovery selection and protection release, ResetClientHostContinuation, ResetCoopSession, ResetCombatSession, pause-menu leave/ResetLocalSessionState, lobby retirement/reset/tick/admission/exclusive/prepare/binding checks, spatial assembly, ParticipantForSlot. Full FoyerLobbyRules compiles from source. Real Harmony installs the product QuickRestart prefix from its installer and observes full reset call counts. GameManager.QuickRestart is an explicit engine endpoint stand-in: records target, calls observer, creates fixture player from prefab. Native selector flag discovery/resources and coroutine player creation are stand-ins; real product selects and submits the flag. Old-run inputs are seeded, not restored by this fixture. Remote foyer arrival and ACK are injected at existing state boundaries; StartSession is a counted endpoint after real commit gates. Steam/transport, GUI, floor reset, combat/cooperation subordinate services, peer removal and persistence are stand-ins; no recovery handshake success, disk save/load, native QuickRestart body, native scene/assets/inventory, full new-run StartSession, Unity timing, real network or pixels are accepted. Missing retirement in old source is not synthesized and should produce business failures. Negative controls mutate only generated source and require compile success, exit 1, named FAIL and no INFRA.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $output }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $output '0Harmony.dll')", "/out:$executable", $generatedPath,
        (Join-Path $SourceDirectory 'EtgMultiplayerLobbyRules.cs'),
        (Join-Path $PSScriptRoot 'FoyerRecoveryRestartTests.cs'), (Join-Path $PSScriptRoot 'FoyerRecoveryRestartNativeStubs.cs'))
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
    $infrastructure = @($testOutput | Where-Object { $_ -match '^INFRA ' })
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count -ne 0 -or $infrastructure.Count) {
            throw 'Foyer recovery baseline failed; see test.log.'
        }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $namedFailures = @($result.failures | Where-Object { $_.StartsWith('FAIL ' + $expectedFailure) })
        if ($result.testExit -ne 1 -or $namedFailures.Count -eq 0 -or $infrastructure.Count) {
            throw 'Negative control did not fail its named business assertion.'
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
