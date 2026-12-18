param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$RoslynDirectory,
    [string]$HarmonyPath = '',
    [string]$Game = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = (Join-Path $PSScriptRoot '../../../..')
if (-not $Source) { $Source = Join-Path $project 'src' }
if (-not $Game) { $Game = Split-Path -Parent $project }
if (-not $HarmonyPath) { $HarmonyPath = Join-Path $Game 'BepInEx/core/0Harmony.dll' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$HarmonyPath = (Resolve-Path -LiteralPath $HarmonyPath).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; nativeExecution = $false; harmonyExecution = $true;
    boundary = 'Actual projected recovery paths and codecs; native, inventory, NPC, transfer and file I/O are stand-ins.' }
try {
    foreach ($assemblyName in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $RoslynDirectory ($assemblyName + '.dll'))
    }
    . (Join-Path $PSScriptRoot '../../../offline/Session/session_authority_projection.ps1')
    $authority = Get-SessionAuthorityProjection $Source
    $order = @{
        BeginHostContinuation = @('checkpoint.players[0].nativeSaveSlot==SaveManager.CurrentSaveSlot',
            'ValidateHostCheckpointAssets(checkpoint);','PersistHostContinuationEpoch(checkpoint,epoch);',
            'ClearPeerState();','sessionAuthority.InstallEpoch(epoch);','EnsureWireSession();',
            'sessionAuthority.RestoreHost();','OnCultistSessionJoinedInFoyer();',
            'sessionAuthority.RestoreHostFloors(checkpoint.floor.generation);','ResetHeartStorageSession();')
        ResetLocalSessionState = @('RetireSessionRecovery();','ClearPeerState();','ClearManualPeer();',
            'wireSessionId=Guid.Empty;','sessionAuthority.LeaveSessionFlags();','ResetHeartStorageSession();',
            'sessionAuthority.ClearFloors();','sessionAuthority.ReleaseSlot();')
    }
    $members = @{
        'EtgMultiplayerModSessionFloorBridge.cs' = @('ResetLocalSessionState')
        'EtgMultiplayerReconnect.cs' = @('InitializeRecovery','RecoverySaveSlotLoadedPostfix','RecoverySlotPath',
            'RefreshRecoverySaveSlot','PrepareClientRecovery','ClearClientInventoryPreparation',
            'RetireClientInventoryPreparation','ClientInventoryPreparationOwnerMatches','PrepareRecoveryForFloorLoad')
        'EtgMultiplayerRestart.cs' = @('RetireSessionRecovery')
        'EtgMultiplayerHostContinuation.cs' = @('InstallHostCheckpointHooks','InitializeHostCheckpoint',
            'HostCheckpointSlotPath','NextHostContinuationEpoch','PersistHostContinuationEpoch',
            'BeginHostContinuation','EndHostCheckpoint','HandleHostRestoreChunk','ResetClientHostContinuation',
            'CheckpointGenerationFlagPrefix','CheckpointGenerationStatPrefix')
        'EtgMultiplayerCheckpointTransfer.cs' = @('ReleaseClientCheckpoint')
        'EtgMultiplayerHostCheckpointState.cs' = @('MaxCheckpointPlayerBytes','CheckpointPlayer','HostCheckpoint',
            'ReadCheckpointBytes','WriteCheckpointString','ReadCheckpointString','ReadCheckpointBool',
            'EncodeCheckpointPlayer','DecodeCheckpointPlayer','EncodeHostCheckpoint','DecodeHostCheckpoint',
            'NativeSessionStats','NativeSavedStats','NativeSessionSynergies','CopyNativeStats','CaptureCheckpointPlayer')
        'EtgMultiplayerRecoveryJournal.cs' = @('RecoveryDrop','ClientRecoveryJournal','ValidateClientJournal',
            'EncodeClientJournal','DecodeClientJournal','CaptureClientJournal')
        'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes','RecoveryMagic','RecoveryFormat',
            'ClientInventoryPreparation','ClientInventoryPreparationPhase','CheckRecoveryInventoryQuarantine',
            'recoveryInventoryQuarantine','HostCheckpointFormat','ClientJournalFormat','RecoveryEquipment','WriteRecoveryEquipment',
            'ReadRecoveryEquipment','RequireRecovery','PackRecoveryFile','UnpackRecoveryFile')
        'EtgMultiplayerGunSoulRecovery.cs' = @('GunSoulRecovery','GunSoulPileRecovery','GunSoulBonfireRecovery',
            'WriteGunSoulRecovery','ReadGunSoulRecovery')
        'EtgMultiplayerFloors.cs' = @('FloorDescriptor','ValidPastRoute','ValidShortcutRoute','PastSceneNames','IsPastScene',
            'ResourcefulRatScene','RatSolutionBytes','ValidRatSolution','RatSolutionMatches')
        'EtgMultiplayerCurrency.cs' = @('RecoveryKindIncome')
        'EtgMultiplayerNpcHostJournal.cs' = @('RecoveryKindNpcHost','NpcHostJournalFormat')
    }
    $declarations = [Collections.Generic.List[string]]::new()
    $locations = [Collections.Generic.List[object]]::new()
    foreach ($fileName in ($members.Keys | Sort-Object)) {
        $sourcePath = Join-Path $Source $fileName
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($sourcePath))
        $root = $tree.GetRoot()
        foreach ($memberName in $members[$fileName]) {
            $nodes = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
                (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $memberName) -or
                    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                        $_.Declaration.Variables.Identifier.ValueText -ccontains $memberName)) -and
                $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
            })
            if ($nodes.Count -ne 1) { throw "Expected one member: $fileName $memberName" }
            if ($order.ContainsKey($memberName)) {
                $body = ($nodes[0].Body.DescendantTokens() | ForEach-Object Text) -join ''
                $at = 0
                foreach ($step in $order[$memberName]) {
                    $at = $body.IndexOf($step, $at, [StringComparison]::Ordinal)
                    if ($at -lt 0) { throw "$memberName missing or out of order: $step" }
                    $at += $step.Length
                }
            }
            $declarations.Add($nodes[0].ToFullString())
            $locations.Add([ordered]@{file=$fileName;member=$memberName;
                line=$tree.GetLineSpan($nodes[0].Span).StartLinePosition.Line + 1})
        }
    }
    $generated = 'using System; using System.Collections.Generic; using System.IO; using System.Net; using System.Text; '
    $generated += 'using System.Security.Cryptography; using System.Reflection; using UnityEngine; using BepInEx; using HarmonyLib; '
    $generated += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + "`n"
    $generated += $authority.Members + "`n" + ($declarations -join "`n") + "`n} }`n" + $authority.Core
    $sourceOutput = Join-Path $Out 'RecoverySaveSlotProduct.cs'
    [IO.File]::WriteAllText($sourceOutput, $generated, [Text.UTF8Encoding]::new($false))
    $result.members = $locations
    $coreDirectory = Split-Path -Parent $HarmonyPath
    foreach ($library in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $coreDirectory $library) -Destination (Join-Path $Out $library)
    }
    # Adapt only the generated fixture copy. Keep slot/floor defaults and all cases,
    # but stage them on the same authority that the projected product reads.
    $fixtureSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../offline/Session/RecoverySaveSlotTests.cs'))
    $setup = [ordered]@{
        'private bool recoveryRuntimeEnabled = true, IsClient, listenFailed, hosting, sessionStarted;' = 'private bool recoveryRuntimeEnabled = true, IsClient, listenFailed;'
        'private uint clientHostResumeCompletedEpoch, sessionEpoch;' = 'private uint clientHostResumeCompletedEpoch;'
        'private int hostSeed, hostFloorCounter, myFloor = 1;' = 'private int hostSeed;'
        'private byte mySlot = 1;' = ''
        'EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();' = 'EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(); plugin.SeedSessionAuthority(slot:1, floor:1);'
        'plugin.sessionEpoch = 100;' = 'plugin.SeedSessionAuthority(epoch:100);'
        'plugin.myFloor = 2;' = 'plugin.SeedSessionAuthority(floor:2);'
        'plugin.IsClient = plugin.sessionStarted = true;' = 'plugin.IsClient = true; plugin.SeedSessionAuthority(started:true);'
        'plugin.IsClient = plugin.sessionStarted = false;' = 'plugin.IsClient = false; plugin.SeedSessionAuthority(started:false);'
        'plugin.sessionEpoch = remote.epoch;' = 'plugin.SeedSessionAuthority(epoch:remote.epoch);'
        'plugin.sessionEpoch = ratRemote.epoch;' = 'plugin.SeedSessionAuthority(epoch:ratRemote.epoch);'
    }
    foreach ($old in $setup.Keys) {
        if (!$fixtureSource.Contains($old)) { throw "Missing save-slot fixture setup: $old" }
        $fixtureSource = $fixtureSource.Replace($old, $setup[$old])
    }
    $fixture = Join-Path $Out 'RecoverySaveSlotTests.cs'
    [IO.File]::WriteAllText($fixture, $fixtureSource, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $Out 'RecoverySaveSlotTests.exe'
    $arguments = @('/nologo','/utf8output','/codepage:65001','/langversion:5','/optimize-',
        "/out:$executable", "/reference:$HarmonyPath", $sourceOutput, $fixture)
    $result.compileCommand = @($compiler) + $arguments
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; see compile.log.' }
    $output = @(& $executable $Out 2>&1)
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $expected = @('initialization-waits-for-native-load','load-postfix-selects-initial-b-slot',
        'same-slot-load-preserves-active-recovery','changed-slot-removes-old-available-and-pending-records',
        'changed-slot-releases-old-preparation-and-completion-caches','host-and-client-paths-scope-to-current-slot',
        'returning-to-original-slot-retains-own-continue-records','same-slot-journal-admitted-for-current-host-connection',
        'same-slot-journal-prepares-inventory-before-floor-load','initialization-after-native-load-uses-ready-slot',
        'role-and-native-slot-form-distinct-paths','checkpoint-player-rejects-out-of-range-native-slot',
        'client-journal-rejects-out-of-range-native-slot','host-file-format-sixteen','client-file-format-seventeen',
        'income-file-format-ten-unchanged','npc-file-format-two-unchanged','old-unscoped-formats-are-not-inferred-or-migrated',
        'framing-only-cj12-through14-admitted-cj15-and-hcp14-refused',
        'client-file-mismatched-slot-rejected-before-admission','mismatched-client-record-cannot-reach-inventory-preparation',
        'host-continue-mismatched-slot-rejected-before-assets-or-write','ending-old-host-checkpoint-writes-its-original-slot',
        'same-slot-host-continue-keeps-existing-continuation','host-a-client-b-is-legal-and-preserves-both-native-slots',
        'client-c-rejects-authoritative-b-record-before-restore','old-unscoped-paths-explain-no-migration-without-admission',
        'old-unscoped-fixture-files-are-not-rewritten-or-copied','checkpoint-roundtrip-retains-rat-solution',
        'checkpoint-encode-rejects-missing-rat-solution','checkpoint-encode-rejects-invalid-rat-solution',
        'checkpoint-decode-rejects-truncated-rat-solution','checkpoint-decode-rejects-invalid-rat-solution',
        'reconnect-checkpoint-restores-the-same-rat-solution','reconnect-checkpoint-rejects-a-different-rat-solution')
    foreach ($saveSlot in @('A','B','C','D')) {
        $expected += 'production-checkpoint-capture-uses-current-native-slot-' + $saveSlot
        $expected += 'production-client-capture-uses-current-native-slot-' + $saveSlot
        $expected += 'checkpoint-player-codec-retains-native-slot-' + $saveSlot
        $expected += 'client-journal-codec-retains-native-slot-' + $saveSlot
    }
    $actual = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' } | ForEach-Object { $_.ToString().Substring(5) })
    $caseDifferences = @(Compare-Object ($expected | Sort-Object) ($actual | Sort-Object))
    if ($result.testExit -ne 0 -or $result.failures.Count -ne 0 -or
        $actual.Count -ne $expected.Count -or $caseDifferences.Count -ne 0) {
        throw 'Fixture failed; see test.log.'
    }
    $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    Write-Output ("SAVE_SLOT checks={0} failures={1} out={2}" -f $result.checks,$result.failures.Count,$Out)
}
catch {
    $result.failure = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
