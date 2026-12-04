[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [ValidateSet('All', 'Authority', 'Native', 'Restore', 'Loss', 'Codec')][string]$Case = 'All',
    [ValidateSet('None', 'PersonalFlag', 'DeathHook', 'SourceLoss', 'CaptureLoss', 'ReportLoss', 'Prepare', 'Clear')]
    [string]$Mutation = 'None'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Use PowerShell 7 -NoProfile.' }
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
$output = Join-Path $tempRoot ('etgm-npc-ox-sources-' + [guid]::NewGuid().ToString('N'))
$scratch = Join-Path $output 'scratch'
$process = $null
$runnerExit = 2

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
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw "Parse error in ${Path}: $($errors[0])" }
    $emitted = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq $Type -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($nodes.Count -ne 1) { throw "Expected one $Type.$name in $Path; found $($nodes.Count)" }
        if ($emitted.Add($nodes[0].SpanStart)) { $nodes[0].ToFullString() }
    }
}

function Read-Type([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw "Parse error in ${Path}: $($errors[0])" }
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "Expected one type $Name in $Path" }
    return $nodes[0].ToFullString()
}

Assert-NoReparse $tempRoot
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }
$null = New-Item -ItemType Directory -Path $scratch
$owner = (Get-Acl -LiteralPath $output).Owner
$result = [ordered]@{
    sourceDirectory = $source; sourceHead = (& git -C $source rev-parse HEAD)
    fixtureDirectory = $PSScriptRoot; nativeRoot = $nativeRoot; outputDirectory = $output
    case = $Case; mutation = $Mutation; status = 'NOT_RUN'; stage = 'extraction'
    compiler = 'Roslyn Emit in runner process'; compileExit = $null; testExit = $null; runnerExit = $null
    cases = $null; checks = $null; failures = $null; infrastructure = $null
    warnings = $null; errors = $null; cleanup = 'NOT_RUN'; negativeControl = $null
    nativeUnity = $false; legacySchema = 'NOT_TESTED'; windowPairing = $false
}
Write-Output "NPC_OX_SOURCES_OUTPUT=$output"
try {
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    $members = [ordered]@{
        'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes','RecoveryMagic','RecoveryFormat','HostCheckpointFormat',
            'ClientJournalFormat','RecoveryEquipment','RecoveryInventory','CaptureRecoveryEquipment','CaptureRecoveryInventory',
            'RequireRecovery','ValidateRecoveryInventory','WriteRecoveryEquipment','ReadRecoveryEquipment',
            'EncodeRecoveryInventory','DecodeRecoveryInventory','PackRecoveryFile','UnpackRecoveryFile')
        'EtgMultiplayerPickupState.cs' = @('MaxPickupStateBytes','PickupStateMinimum','PickupState','EncodePickupState','DecodePickupState')
        'EtgMultiplayerRecoveryJournal.cs' = @('RecoveryDrop','ClientRecoveryJournal','ValidateClientJournal',
            'EncodeClientJournal','DecodeClientJournal','CaptureClientJournal')
        'EtgMultiplayerVitals.cs' = @('VitalsEquipBytes','VitalsRecordSize','VitalsCoreSize','PlayerVitals',
            'WriteVitalsRecord','WriteVitalsCore','ReadVitalsRecord','ReadVitalsCore')
        'EtgMultiplayerNpcContributions.cs' = @('MaxNpcContributions','NpcDebitEvidence','NpcContribution',
            'SameNpcEquipment','WriteNpcContributions','ReadNpcContributions','ValidateNpcContributionJournal','ValidateNpcContributionInventory')
        'EtgMultiplayerNpcRewardReceipt.cs' = @('NpcRewardEvidence','WriteNpcRewardEvidence','ReadNpcRewardEvidence','ValidateNpcRewardGroups')
        'EtgMultiplayerNpcJailRecovery.cs' = @('NpcJailFlags','NpcJailRecovery','NpcJailFsmRecovery','WriteNpcJailRecovery','ReadNpcJailRecovery')
        'EtgMultiplayerNpcInteraction.cs' = @('NpcGiverPicked','NpcGiverRoom')
        'EtgMultiplayerHostCheckpointState.cs' = @('NativeSessionStats','ReadCheckpointBool')
        'EtgMultiplayerGunSoulRecovery.cs' = @('GunSoulRecovery','GunSoulPileRecovery','GunSoulBonfireRecovery',
            'WriteGunSoulRecovery','ReadGunSoulRecovery')
        'EtgMultiplayerHostContinuation.cs' = @('CheckpointGenerationFlagPrefix','CheckpointGenerationStatPrefix')
        'EtgMultiplayerGenerationAuthority.cs' = @('clientGenAuthority','clientGenAuthorityFloor','clientGenAuthorityEpoch',
            'genAuthorityOverrides','genAuthorityMisses','GenAuthorityMissLogCap','genAuthorityMissLogged','generationAssemblyOpen',
            'ClientHasGenAuthorityForCurrentFloor','GenAuthorityTryOverride','GenAuthorityKeyFlag','GenAuthorityKeyStat',
            'GenAuthOverrideFlag','GenAuthOverrideStat','TryParseGenAuthNum')
        'EtgMultiplayerReconnect.cs' = @('PrepareRecoveryForFloorLoad','PersistClientRecovery')
        'EtgMultiplayerRecoveryCommit.cs' = @('RestoreClientJournalTransaction','CleanupClientRecoveryStage')
        'EtgMultiplayerRooms.cs' = @('ClearNetworkRooms')
        'EtgMultiplayerMod.cs' = @('ParseConnectTarget','MaxPeers')
        'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
        'EtgMultiplayerWorld.cs' = @('WorldEnvelopeSize','MsgWorldEnvelope')
        'EtgMultiplayerPickups.cs' = @('MsgPickupDrop','PickupHeaderSize','PickupSpawnLength')
        'EtgMultiplayerNpcJailKey.cs' = @('NpcJailKeyId')
    }
    $imports = 'using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Net; using System.Net.Sockets; using System.Reflection; using System.Security.Cryptography; using System.Text; using HarmonyLib; using UnityEngine; using Dungeonator;'
    $product = [Text.StringBuilder]::new()
    $null = $product.AppendLine($imports + ' namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $members.Keys) {
        foreach ($member in (Read-Members (Join-Path $source "src/$file") 'EtgMultiplayerPlugin' $members[$file])) {
            $null = $product.AppendLine($member)
        }
    }
    $null = $product.AppendLine('} public static class WireProtocol {')
    foreach ($member in (Read-Members (Join-Path $source 'src/EtgMultiplayerProtocol.cs') 'WireProtocol' @('Magic','Revision','EnvelopeSize','MsgWorldEnvelope'))) {
        $null = $product.AppendLine($member)
    }
    $null = $product.AppendLine('}')
    foreach ($type in @('SteamJoinTarget','SteamJoinTargets')) {
        $null = $product.AppendLine((Read-Type (Join-Path $source 'src/EtgMultiplayerSteamLobby.cs') $type))
    }
    $null = $product.AppendLine('}')
    [IO.File]::WriteAllText((Join-Path $scratch 'ProductMembers.cs'), $product.ToString())
    foreach ($file in @('EtgMultiplayerNpcOxSources.cs','EtgMultiplayerNpcOxSourceWire.cs','EtgMultiplayerNpcOxJournal.cs',
        'EtgMultiplayerNpcOxRecovery.cs','NpcTradeLedger.cs','EtgMultiplayerMeterWire.cs','EtgMultiplayerProjectileWire.cs')) {
        Copy-Item -LiteralPath (Join-Path $source "src/$file") -Destination $scratch
    }
    $nativeMembers = [ordered]@{
        'AIActor' = @('HandleRewards','HandleLootPinata')
        'Dungeonator/DungeonData' = @('DistributeComplexSecretPuzzleItems')
        'PlayerController' = @('AcquirePuzzleItem','UsePuzzleItem','ClearPerLevelData')
        'LootEngine' = @('SpawnItem','SpawnInternal','TryGivePrefabToPlayer','BecomeViableItem')
        'DebrisObject' = @('FallIntoPit','MaybeRespawnIfImportant')
        'BasicInteractItemGiver' = @('pickupIdToGive','flagToSetOnAcquisition','destroyThisOnAcquisition','m_pickedUp','m_room','Start','Interact')
        'BalloonAttachmentDoer' = @('AttachTarget','m_currentOffset','m_mesh','m_vertices','m_sprite','m_stringFilter','Initialize','OnDestroy')
        'GameStatsManager' = @('GetFlag','GetPlayerStatValue','GetCurrentRobotArmTileset')
        'GameStats' = @('GetStatValue','SetStat')
    }
    $native = [Text.StringBuilder]::new()
    $null = $native.AppendLine('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; using Dungeonator; using Object = UnityEngine.Object;')
    foreach ($file in $nativeMembers.Keys) {
        $type = $file.Split('/')[-1]
        if ($file.Contains('/')) { $null = $native.AppendLine('namespace Dungeonator {') }
        $modifier = if ($type -eq 'LootEngine') { 'static ' } else { '' }
        $null = $native.AppendLine("public ${modifier}partial class $type {")
        foreach ($member in (Read-Members (Join-Path $nativeRoot "$file.cs") $type $nativeMembers[$file])) {
            $null = $native.AppendLine($member)
        }
        $null = $native.AppendLine('}')
        if ($file.Contains('/')) { $null = $native.AppendLine('}') }
    }
    [IO.File]::WriteAllText((Join-Path $scratch 'NativeMembers.cs'), $native.ToString())
    foreach ($file in @('RobotArmItem.cs','RobotArmBalloonsItem.cs','RobotArmQuestController.cs',
        'GungeonFlags.cs','TrackedStats.cs','PlayableCharacters.cs','CharacterSpecificGungeonFlags.cs')) {
        Copy-Item -LiteralPath (Join-Path $nativeRoot $file) -Destination $scratch
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcOxSourceTests.cs') -Destination $scratch
    . (Join-Path $PSScriptRoot 'RecoveryScenesFixture.ps1')
    [IO.File]::WriteAllText((Join-Path $scratch 'RecoveryScenes.cs'), (Read-RecoveryScenesFixture $source))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcEmptyRecoveryDependencies.cs') -Destination $scratch
    $result.productMembers = $members
    $result.nativeMembers = $nativeMembers
    $changes = @{
        PersonalFlag = @('EtgMultiplayerNpcOxSources.cs', 'stats.m_flags.Contains(flag) : stats.GetFlag(flag)', 'stats.GetFlag(flag) : stats.GetFlag(flag)', 'authority: Ox setup ignores host delivered flag')
        DeathHook = @('EtgMultiplayerNpcOxSources.cs', 'postfix: new HarmonyMethod(hooks, "NpcOxDeathPostfix")', 'postfix: new HarmonyMethod(hooks, "FixtureNoDeath")', 'native: actual rewards release assigned sources')
        SourceLoss = @('EtgMultiplayerNpcOxSources.cs', 'if (ObserveNpcOxSourceLoss()) PersistClientRecovery();', '', 'loss-show: destroyed source is terminal')
        CaptureLoss = @('EtgMultiplayerNpcOxJournal.cs', 'ObserveNpcOxSourceLoss();', '', 'loss-capture: capture observes loss before show')
        ReportLoss = @('EtgMultiplayerNpcOxSourceWire.cs', 'writer.Write(progress.Arm.State); writer.Write(progress.Balloons.State);', 'writer.Write((byte)0); writer.Write((byte)0);', 'loss-report: host accepts terminal report')
        Prepare = @('ProductMembers.cs', 'PrepareNpcOxRecovery(journal);', '', 'restore-combined: preload restores stage before native setup')
        Clear = @('ProductMembers.cs', 'ClearNpcOxSources();', '', 'restore-clear: room cleanup clears source state')
    }
    if ($Mutation -ne 'None') {
        $change = $changes[$Mutation]
        $path = Join-Path $scratch $change[0]
        $text = [IO.File]::ReadAllText($path)
        if ([regex]::Matches($text, [regex]::Escape($change[1])).Count -ne 1) { throw "Mutation not unique: $Mutation" }
        [IO.File]::WriteAllText($path, $text.Replace($change[1], $change[2]))
    }
    $core = Join-Path $game 'BepInEx/core'
    foreach ($library in @('0Harmony.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll','Mono.Cecil.dll','HarmonyXInterop.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $library) -Destination $scratch
    }
    $result.stage = 'compile'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($file in (Get-ChildItem -LiteralPath $scratch -Filter '*.cs' -File | Sort-Object Name)) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName), $null, $file.FullName))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    foreach ($library in @('mscorlib.dll','System.dll','System.Core.dll')) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $library)))
    }
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $scratch '0Harmony.dll')))
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
    $options = $options.WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Debug)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('NpcOxSourceTests', $trees.ToArray(), $references.ToArray(), $options)
    $executable = Join-Path $scratch 'NpcOxSourceTests.exe'
    $stream = [IO.File]::Create($executable)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    $diagnostics = @($emitted.Diagnostics | ForEach-Object ToString)
    $diagnostics | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8NoBOM
    $result.warnings = @($emitted.Diagnostics | Where-Object Severity -eq 'Warning').Count
    $result.errors = @($emitted.Diagnostics | Where-Object Severity -eq 'Error').Count
    $result.compileExit = if ($emitted.Success) { 0 } else { 1 }
    Write-Output "NPC_OX_SOURCES_COMPILE exit=$($result.compileExit) errors=$($result.errors) warnings=$($result.warnings)"
    if (-not $emitted.Success) {
        $result.status = 'COMPILE_FAILED'
        Write-Output (($emitted.Diagnostics | Where-Object Severity -eq 'Error' | Select-Object -First 1).ToString())
        throw "Compilation failed: $output/compile.log"
    }
    $result.stage = 'test'
    $process = Start-Process -FilePath $executable -ArgumentList $Case -WorkingDirectory $scratch -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'test.log') -RedirectStandardError (Join-Path $output 'test.err.log')
    $seconds = 0
    while (-not $process.WaitForExit(1000)) {
        $seconds++
        if ($seconds % 15 -eq 0) { Write-Output "NPC_OX_SOURCES_WAIT seconds=$seconds pid=$($process.Id)" }
    }
    $result.testExit = $process.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $output 'test.log'))
    Write-Output $log
    $summary = [regex]::Match($log, 'NPC-OX-SOURCES cases=(\d+) checks=(\d+) failures=(\d+) infrastructure=(\d+)')
    if (-not $summary.Success) { throw 'Missing fixture summary.' }
    $result.cases = [int]$summary.Groups[1].Value
    $result.checks = [int]$summary.Groups[2].Value
    $result.failures = [int]$summary.Groups[3].Value
    $result.infrastructure = [int]$summary.Groups[4].Value
    if ($result.infrastructure -gt 0 -or $result.testExit -notin @(0,1) -or $result.cases -eq 0) { throw 'Fixture infrastructure failure.' }
    if (($result.failures -eq 0) -ne ($result.testExit -eq 0)) { throw 'Inconsistent test summary and process exit.' }
    $result.status = if ($result.failures -eq 0) { 'PASSED' } else { 'FAILED' }
    if ($Mutation -ne 'None') {
        $expected = 'FAIL ' + $changes[$Mutation][3]
        $result.negativeControl = @{ expectedFailure = $expected; confirmed = ($result.testExit -eq 1 -and $log.Contains($expected)) }
        if (-not $result.negativeControl.confirmed) { throw 'Negative control did not reach its named behavioral failure.' }
    }
    $runnerExit = $result.testExit
} catch {
    if ($result.status -ne 'COMPILE_FAILED') { $result.status = 'INFRA_FAILED' }
    $result.error = $_.Exception.ToString()
    Write-Output "NPC_OX_SOURCES_INFRA=$($result.error)"
    $runnerExit = 2
} finally {
    try {
        if ($process -and -not $process.HasExited) { throw "Owned process still active: $($process.Id)" }
        $target = [IO.Path]::GetFullPath($scratch)
        if ([IO.Path]::GetDirectoryName($target) -cne $output -or [IO.Path]::GetFileName($target) -cne 'scratch' -or
            [IO.Path]::GetDirectoryName($output) -cne $tempRoot) { throw 'Cleanup target outside owned output.' }
        Assert-NoReparse $target
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        foreach ($entry in Get-ChildItem -LiteralPath $target -Recurse -Force) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse descendant: $($entry.FullName)" }
        }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        Remove-Item -LiteralPath $target -Recurse -Force
        $result.cleanup = 'REMOVED_SCRATCH'
    } catch {
        $result.cleanup = 'BLOCKED'; $result.cleanupError = $_.Exception.Message; $runnerExit = 2
    }
    $result.runnerExit = $runnerExit
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_OX_SOURCES_RESULT=$output/result.json status=$($result.status) cleanup=$($result.cleanup) runnerExit=$runnerExit"
}
exit $runnerExit
