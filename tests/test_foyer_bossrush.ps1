#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$EntrySourceDirectory,
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'ordinary-bypass', 'ordinary-paid', 'payment', 'rotation', 'departing',
        'renderer', 'selection', 'client', 'member', 'commit', 'timer', 'frozen-entry', 'foot',
        'expiry', 'reset', 'ack', 'countdown', 'start-mode', 'start-shortcut-floor',
        'start-shortcut-first', 'client-payment', 'readiness-reset', 'rush-start', 'rush-mode', 'rush-ordinary')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerMod.cs')) { $SourceDirectory = Join-Path $SourceDirectory 'src' }
if (-not $EntrySourceDirectory) { $EntrySourceDirectory = $SourceDirectory }
$EntrySourceDirectory = [IO.Path]::GetFullPath($EntrySourceDirectory)
if (Test-Path -LiteralPath (Join-Path $EntrySourceDirectory 'src/EtgMultiplayerFoyerBossRush.cs')) {
    $EntrySourceDirectory = Join-Path $EntrySourceDirectory 'src'
}
if (-not $DecompiledDirectory) { $DecompiledDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Output must be a fresh direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
$core = Join-Path $GameDirectory 'BepInEx/core'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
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

function Read-Member($Class, [string]$Name) {
    $members = @($Class.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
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

$entry = [IO.File]::ReadAllText((Join-Path $EntrySourceDirectory 'EtgMultiplayerFoyerBossRush.cs'))
$gate = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerFoyerGate.cs') 'EtgMultiplayerPlugin'
$lobby = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerFoyerLobby.cs') 'EtgMultiplayerPlugin'
$mod = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs') 'EtgMultiplayerPlugin'
$combat = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerCombat.cs') 'EtgMultiplayerPlugin'
$members = [ordered]@{}
foreach ($name in @('ObserveFoyerSlot', 'IsMainFoyerDoor', 'FoyerAssemblyPoint', 'FoyerAssemblyMask', 'EvaluateFoyerGate', 'TickFoyerGate')) {
    $members[$name] = Read-Member $gate $name
}
foreach ($name in @('lobbyHolds', 'lobbyAcknowledgedRequests', 'ConnectedLobbyMembers', 'ResetLobbyReadiness',
    'LocalFoyerReady', 'LobbyCharactersKnown', 'RequestLobbyStart', 'CancelLobbyStart',
    'CountLobbyMembers', 'LobbyMissingMembers', 'TickFoyerLobby', 'AcceptLobbyAck')) {
    $members[$name] = Read-Member $lobby $name
}
$members['StartSession'] = Read-Member $mod 'StartSession'
$members['IsFinite'] = Read-Member $combat 'IsFinite'
$mutations = @{
    'ordinary-bypass' = @('entry', 'if (plugin.IsClient) return false;',
        'if (plugin.IsClient) return false; ShortcutDefinition? choice = ReadFoyerRushSelection(__instance); if (!plugin.foyerRushFrozen && choice.HasValue && !choice.Value.IsBossRush && !choice.Value.IsSuperBossRush) return true;')
    'ordinary-paid' = @('entry', '(!choice.Value.IsBossRush && !choice.Value.IsSuperBossRush)', 'false')
    'payment' = @('entry', '(RushPaid != null && (bool)RushPaid.GetValue(foyerRushElevator))', 'true')
    'rotation' = @('entry', '&& RushRotating != null && !(bool)RushRotating.GetValue(foyerRushElevator)', '')
    'departing' = @('entry', '&& RushDeparting != null && !(bool)RushDeparting.GetValue(foyerRushElevator)', '')
    'renderer' = @('entry', '&& foyerRushFloor.renderer.enabled', '')
    'selection' = @('entry', '&& (!foyerRushFrozen || choice.Equals(foyerRushSelection))', '')
    'client' = @('entry', 'if (plugin.IsClient) return false;', 'if (plugin.IsClient) return true;')
    'member' = @('entry', 'plugin.FoyerRushAssemblyMask() == plugin.lobbyLoadMembers', 'true')
    'commit' = @('entry', 'plugin.sessionStarted && plugin.foyerRushFrozen', 'true')
    'timer' = @('StartSession', 'startLoadTimer = nativeRestart || foyerRushFrozen ? -1f : 2f;', 'startLoadTimer = 2f;')
    'frozen-entry' = @('entry', 'return lobbyStage == 0 && FoyerRushAvailable()', 'return FoyerRushAvailable()')
    'foot' = @('entry', 'point = player.SpriteBottomCenter.XY();', 'point = player.transform.position;')
    'expiry' = @('ObserveFoyerSlot', 'Time.unscaledTime - peer.lastPacketTime <= 1.5f', 'true')
    'reset' = @('entry', 'foyerRushFrozen = false;', ';')
    'readiness-reset' = @('ResetLobbyReadiness', 'ResetFoyerRushEntry();', ';')
    'ack' = @('TickFoyerLobby', 'else if ((lobbyAcks & members) == members)', 'else if (true)')
    'countdown' = @('TickFoyerLobby', 'lobbyStage == 2 && Time.unscaledTime >= lobbyCountdownAt', 'lobbyStage == 2')
    'start-mode' = @('StartSession', 'gm.CurrentGameMode = GameManager.GameMode.NORMAL;', ';')
    'start-shortcut-floor' = @('StartSession', 'gm.LastShortcutFloorLoaded = 0;', ';')
    'start-shortcut-first' = @('StartSession', 'gm.IsLoadingFirstShortcutFloor = false;', ';')
    'client-payment' = @('entry', 'if (plugin == null || !plugin.IsClient || !GameManager.Instance.IsFoyer) return true;',
        'if (true) return true;')
    'rush-start' = @('TickFoyerLobby', 'foyerRushElevator.StartCoroutine(foyerRushElevator.TriggerShortcut());', ';')
    'rush-mode' = @('native', 'GameManager.Instance.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;',
        'GameManager.Instance.CurrentGameMode = GameManager.GameMode.BOSSRUSH;')
    'rush-ordinary' = @('TickFoyerLobby', ' && (foyerRushSelection.Value.IsBossRush || foyerRushSelection.Value.IsSuperBossRush)', '')
}
if ($NegativeControl -ne 'none') {
    $mutation = $mutations[$NegativeControl]
    if ($mutation[0] -eq 'entry') { $entry = Replace-Once $entry $mutation[1] $mutation[2] }
    elseif ($mutation[0] -ne 'native') { $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2] }
}
$generated = "using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"
$generated += ($members.Values -join "`n") + "`n}}`n"
$native = Read-Type (Join-Path $DecompiledDirectory 'ShortcutElevatorController.cs') 'ShortcutElevatorController'
$nativeGenerated = "using System; using System.Collections; using System.Collections.Generic; using UnityEngine;`npublic partial class ShortcutElevatorController {`n"
foreach ($name in @('OnElevatorTriggerEnter', 'DetermineAvailableShortcuts', 'HandleRushTriggerEntered', 'SetBossRushPaymentValid', 'TriggerShortcut')) {
    $nativeGenerated += '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' +
        (Read-Member $native $name) + "`n"
}
$ungated = (Read-Member $native 'OnElevatorTriggerEnter').Replace('void OnElevatorTriggerEnter(', 'void NativeUngatedCollision(')
$nativeGenerated += $ungated + "`n}`n"
$definition = Read-Type (Join-Path $DecompiledDirectory 'ShortcutDefinition.cs') 'ShortcutDefinition'
$nativeGenerated += $definition.ToString()
if ($NegativeControl -eq 'rush-mode') { $nativeGenerated = Replace-Once $nativeGenerated $mutation[1] $mutation[2] }
Write-Output "FOYER_OUTPUT=$output"
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$entryPath = Join-Path $output 'FoyerEntry.cs'
$generatedPath = Join-Path $output 'FoyerSourceMembers.cs'
$nativePath = Join-Path $output 'NativeShortcutMembers.cs'
$executable = Join-Path $output 'FoyerBossRushTests.exe'
$scratch = @($entryPath, $generatedPath, $nativePath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1370; negativeControl = $NegativeControl
    sourceDirectory = $SourceDirectory; entrySourceDirectory = $EntrySourceDirectory
    decompiledDirectory = [IO.Path]::GetFullPath($DecompiledDirectory)
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    cleanupFiles = @($scratch | ForEach-Object { [IO.Path]::GetFileName($_) })
    nativeUnityExecution = $false; gameAssemblyLoaded = $false; harmonyPatchExecution = $true
    recoveryBoundary = 'Ordinary foyer entry scenarios contain no old recovery journal, continuation checkpoint or pending peer recovery. RetireFoyerRecovery is a no-op dependency stub; existing admission/exclusive stubs do not test recovery gates. Recovery retirement and no-player recovery selection belong to the separate #1072 FoyerRecoveryRestartTests fixture, not this entry/prepare regression.'
    boundary = 'Actual foyer entry source, full gate/prepare/ACK/countdown/StartSession, ConnectedLobbyMembers and ResetLobbyReadiness methods, lobby rules and native elevator collision/unlock/payment announcement/TriggerShortcut methods. Member departure removes fixture peers; one case calls the real readiness reset at the DropConnection boundary, another reaches it through the real lobby tick membership change. Full DropConnection and transport cleanup are not executed. Harmony patches CLR stand-ins; poses, renderer, coroutine scheduler, native loading, seed/reset services outside lobby readiness, transport, admission/binding services and meta writers are stand-ins. No actual fee transfer, save writes, floor synchronization, Unity or Steam acceptance.'
}
try {
    [IO.File]::WriteAllText($entryPath, $entry, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($nativePath, $nativeGenerated, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $name) -Destination $output }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $output '0Harmony.dll')", "/out:$executable",
        $entryPath, $generatedPath, $nativePath, (Join-Path $SourceDirectory 'EtgMultiplayerLobbyRules.cs'),
        (Join-Path $PSScriptRoot 'FoyerBossRushTests.cs'), (Join-Path $PSScriptRoot 'ShortcutEntryTests.cs'))
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $testOutput = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $result.checks = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL:)' }).Count
    $result.failures = @($testOutput | Where-Object { $_ -match '^FAIL:' })
    if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count -ne 0) { throw 'Offline foyer fixture failed; see test.log.' }
    if ($NegativeControl -ne 'none') { throw 'Negative control escaped business assertions.' }
    $result.status = 'PASS_OFFLINE_ONLY'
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
