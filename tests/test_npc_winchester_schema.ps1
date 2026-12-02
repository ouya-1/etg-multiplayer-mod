param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceRevision = '',
    [ValidateSet('none', 'legacy16-compat-lost', 'winchester-tail-lost', 'reward-equipment-lost',
        'winchester-chest-lost', 'truncated-payload-accepted', 'target-mask-unchecked',
        'shop-state-lost', 'gunsling-reward-lost', 'cold-database-lookup', 'ground-rat-ignore-lost',
        'ground-rat-clear-lost', 'waiting-remainder-lost', 'shot-section-lost',
        'shot-last-unchecked', 'shot-range-unchecked', 'gunsoul-tail-lost')][string]$Mutation = 'none',
    [switch]$IncludeMutations,
    [int]$TimeoutSeconds = 60,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-winchester-schema-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_NO_PROFILE_REQUIRED' }
if ($IncludeMutations -and $Mutation -ne 'none') { throw 'SELECT_ONE_MUTATION_OR_INCLUDE_ALL' }
$project = (Resolve-Path -LiteralPath $SourceDirectory).Path
$native = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    [IO.Path]::GetFileName($output) -notlike 'etgm-winchester-schema-*') { throw 'FRESH_SCHEMA_TEMP_CHILD_REQUIRED' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    for ($cursor = [IO.Path]::GetFullPath($Path); $cursor; $cursor = [IO.Path]::GetDirectoryName($cursor)) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_ANCESTOR: $cursor"
        }
    }
}
Assert-NoReparse $output
$revision = ''
if ($SourceRevision) {
    $resolved = @(& git -C $project rev-parse --verify --end-of-options "$SourceRevision^{commit}")
    if ($LASTEXITCODE -ne 0) { throw 'SOURCE_REVISION_MISSING' }
    $revision = ($resolved -join '').Trim()
}
foreach ($parser in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $parser)
}
$sourceCache = @{}
function Read-Source([string]$Path, [string]$Commit) {
    $key = "$Commit/$Path"
    if (-not $sourceCache.ContainsKey($key)) {
        if ($Commit) {
            $lines = @(& git -C $project show "${Commit}:${Path}")
            if ($LASTEXITCODE -ne 0) { throw "HISTORICAL_SOURCE_MISSING: $Commit $Path" }
            $sourceCache[$key] = $lines -join "`n"
        } else {
            $sourceCache[$key] = [IO.File]::ReadAllText((Join-Path $project $Path))
        }
    }
    return $sourceCache[$key]
}
function Members([string]$Text, [string]$ClassName, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq 'Error').Count) { throw "SOURCE_SYNTAX_ERROR: $ClassName" }
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName
    })
    if ($classes.Count -ne 1) { throw "CLASS_NOT_UNIQUE: $ClassName" }
    foreach ($name in $Names) {
        $matches = @($classes[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -ne 1) { throw "MEMBER_NOT_UNIQUE: $ClassName.$name" }
        $matches[0].ToString()
    }
}
function Type-Text([string]$Text, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $matches = @($tree.GetRoot().DescendantNodes() | Where-Object {
        (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -or
         ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax])) -and $_.Identifier.ValueText -ceq $Name
    })
    if ($matches.Count -ne 1) { throw "TYPE_NOT_UNIQUE: $Name" }
    return $matches[0].ToString()
}
$testText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'NpcWinchesterSchemaTests.cs'))
$imports = 'using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Net; using System.Net.Sockets; using System.Text; using System.Security.Cryptography; using UnityEngine; using Dungeonator;'
$selections = [ordered]@{
    'src/EtgMultiplayerRecoveryJournal.cs' = @('RecoveryDrop', 'ClientRecoveryJournal', 'ValidateClientJournal', 'EncodeClientJournal', 'DecodeClientJournal')
    'src/EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes', 'RecoveryMagic', 'RecoveryFormat', 'HostCheckpointFormat',
        'ClientJournalFormat', 'PackRecoveryFile', 'UnpackRecoveryFile', 'RecoveryEquipment', 'RecoveryInventory',
        'RequireRecovery', 'ValidateRecoveryInventory', 'WriteRecoveryEquipment', 'ReadRecoveryEquipment',
        'EncodeRecoveryInventory', 'DecodeRecoveryInventory')
    'src/EtgMultiplayerPickupState.cs' = @('MaxPickupStateBytes', 'PickupStateMinimum', 'PickupState', 'EncodePickupState', 'DecodePickupState')
    'src/EtgMultiplayerVitals.cs' = @('VitalsEquipBytes', 'VitalsRecordSize', 'VitalsCoreSize', 'PlayerVitals',
        'WriteVitalsRecord', 'WriteVitalsCore', 'ReadVitalsRecord', 'ReadVitalsCore')
    'src/EtgMultiplayerNpcContributions.cs' = @('MaxNpcContributions', 'NpcDebitEvidence', 'NpcContribution',
        'WriteNpcContributions', 'ReadNpcContributions', 'ValidateNpcContributionJournal', 'ValidateNpcContributionInventory', 'SameNpcEquipment')
    'src/EtgMultiplayerNpcRewardReceipt.cs' = @('NpcRewardEvidence', 'WriteNpcRewardEvidence', 'ReadNpcRewardEvidence', 'ValidateNpcRewardGroups')
    'src/EtgMultiplayerCombat.cs' = @('IsFinite')
    'src/EtgMultiplayerMod.cs' = @('MaxPeers', 'ParseConnectTarget')
    'src/EtgMultiplayerWorld.cs' = @('MsgWorldEnvelope', 'WorldEnvelopeSize')
    'src/EtgMultiplayerPickups.cs' = @('MsgPickupDrop', 'PickupHeaderSize', 'PickupSpawnLength')
    'src/EtgMultiplayerNpcHostJournal.cs' = @('RecoveryKindNpcHost', 'NpcHostJournalFormat')
}
$jailMembers = @('NpcJailFlags', 'NpcJailRecovery', 'NpcJailFsmRecovery', 'WriteNpcJailRecovery', 'ReadNpcJailRecovery')
$taskMembers = @('NpcGunslingPhase', 'NpcGunslingTask', 'WriteNpcGunslingTasks', 'ReadNpcGunslingTasks')
$gunSoulMembers = @('GunSoulRecovery', 'GunSoulPileRecovery', 'GunSoulBonfireRecovery',
    'WriteGunSoulRecovery', 'ReadGunSoulRecovery')
$shopMembers = @('NpcShopPersonal', 'NpcShopRecovery', 'NpcShopState', 'NpcShopSlot', 'WriteNpcShopPersonal',
    'ReadNpcShopPersonal', 'WriteNpcShopRecovery', 'ReadNpcShopRecovery', 'WriteNpcShopState', 'ReadNpcShopState')
function Product-Unit([int]$Version, [string]$Commit) {
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add($imports + ' namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $selections.Keys) {
        foreach ($member in (Members (Read-Source $file $Commit) 'EtgMultiplayerPlugin' $selections[$file])) { $pieces.Add($member) }
    }
    if ($Version -ge 13) {
        foreach ($member in (Members (Read-Source 'src/EtgMultiplayerNpcJailRecovery.cs' $Commit) 'EtgMultiplayerPlugin' $jailMembers)) { $pieces.Add($member) }
        foreach ($member in (Members (Read-Source 'src/EtgMultiplayerNpcJailKey.cs' $Commit) 'EtgMultiplayerPlugin' @('NpcJailKeyId'))) { $pieces.Add($member) }
    }
    if ($Version -ge 14) {
        foreach ($member in (Members (Read-Source 'src/EtgMultiplayerNpcGunslingTaskRecovery.cs' $Commit) 'EtgMultiplayerPlugin' $taskMembers)) { $pieces.Add($member) }
    }
    if ($Version -ge 15) {
        foreach ($member in (Members (Read-Source 'src/EtgMultiplayerNpcOxJournal.cs' $Commit) 'EtgMultiplayerPlugin' @('WriteNpcOxProgress', 'ReadNpcOxProgress'))) { $pieces.Add($member) }
        foreach ($member in (Members (Read-Source 'src/EtgMultiplayerNpcShopRecovery.cs' $Commit) 'EtgMultiplayerPlugin' $shopMembers)) { $pieces.Add($member) }
        foreach ($member in (Members (Read-Source 'src/EtgMultiplayerHostCheckpointState.cs' $Commit) 'EtgMultiplayerPlugin' @('WriteCheckpointString', 'ReadCheckpointString', 'ReadCheckpointBool'))) { $pieces.Add($member) }
    }
    if ($Version -ge 16) {
        foreach ($member in (Members (Read-Source 'src/EtgMultiplayerGunSoulRecovery.cs' $Commit) 'EtgMultiplayerPlugin' $gunSoulMembers)) { $pieces.Add($member) }
    }
    if ($Version -ge 17) {
        $winchester = Read-Source 'src/EtgMultiplayerNpcWinchesterRecovery.cs' $Commit
        $chest = Read-Source 'src/EtgMultiplayerNpcWinchesterChestRecovery.cs' $Commit
        $shots = Read-Source 'src/EtgMultiplayerNpcWinchesterShotsRecovery.cs' $Commit
        foreach ($member in (Members $winchester 'EtgMultiplayerPlugin' @(
            'NpcWinchesterPhase', 'NpcWinchesterGame', 'WriteNpcWinchesterGames', 'ReadNpcWinchesterGames', 'NpcWinchesterBitCount'))) { $pieces.Add($member) }
        $pieces.Add((Type-Text $shots 'NpcWinchesterShot'))
        foreach ($member in (Members $shots 'EtgMultiplayerPlugin' @('WriteNpcWinchesterShots', 'ReadNpcWinchesterShots'))) { $pieces.Add($member) }
        $pieces.Add((Type-Text $chest 'NpcWinchesterChestItem'))
        foreach ($member in (Members $chest 'EtgMultiplayerPlugin' @('WriteNpcWinchesterChest', 'ReadNpcWinchesterChest'))) { $pieces.Add($member) }
        $pieces.Add((Type-Text $chest 'NpcWinchesterChest'))
    }
    $pieces.Add(@'
private sealed class NpcGunPayment { }
private static bool IsCompletePacket(byte[] packet) { throw new NotSupportedException("World drop execution is outside schema scope."); }
private static Guid ReadParticipantId(byte[] packet, int offset) { throw new NotSupportedException("World drop execution is outside schema scope."); }
private static PickupState ReadPickupMessage(byte[] packet, out int identifier, out Vector2 position) { throw new NotSupportedException("World drop execution is outside schema scope."); }
'@)
    if ($Version -lt 17) {
        $builders = @('Journal', 'EquipmentBytes', 'AddTrade', 'AddContributions')
        if ($Version -ge 13) { $builders += 'AddJail' }
        if ($Version -ge 14) { $builders += 'AddTasks' }
        if ($Version -ge 15) { $builders += @('OxProgress', 'Shop') }
        if ($Version -ge 16) { $builders += 'GunSoulProgress' }
        foreach ($member in (Members $testText 'EtgMultiplayerPlugin' $builders)) { $pieces.Add($member) }
        $body = 'public static byte[] HistoricalFile(bool populated) { ClientRecoveryJournal journal = Journal(); if (populated) { AddContributions(journal); AddTrade(journal);'
        if ($Version -ge 13) { $body += 'AddJail(journal);' }
        if ($Version -ge 14) { $body += 'AddTasks(journal);' }
        if ($Version -ge 15) { $body += 'journal.ox = OxProgress(); journal.shop = Shop();' }
        if ($Version -ge 16) { $body += 'journal.gunSoul = GunSoulProgress();' }
        $pieces.Add($body + '} return PackRecoveryFile(2, EncodeClientJournal(journal)); }')
    }
    $pieces.Add('}}')
    foreach ($support in @(@('src/EtgMultiplayerProtocol.cs', 'WireProtocol', @('Magic', 'MsgWorldEnvelope', 'EnvelopeSize')),
        @('src/EtgMultiplayerSteamLobby.cs', 'SteamJoinTargets', @('MinLobbyDigits', 'MaxLobbyDigits', 'PeerPrefix', 'IsSteamPeerAddress', 'Classify')))) {
        $pieces.Add('namespace EtgMultiplayer { public static class ' + $support[1] + ' {')
        foreach ($member in (Members (Read-Source $support[0] $Commit) $support[1] $support[2])) { $pieces.Add($member) }
        $pieces.Add('}}')
    }
    $pieces.Add('namespace EtgMultiplayer { public enum SteamJoinTarget { Invalid, IpAddress, SteamLobbyId } }')
    if ($Version -ge 15) {
        $pieces.Add('namespace EtgMultiplayer {' + (Type-Text (Read-Source 'src/EtgMultiplayerNpcShopRecovery.cs' $Commit) 'NpcShopBelloState') + '}')
    }
    return ($pieces -join "`n")
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "MUTATION_POINT_NOT_UNIQUE: $Before" }
    return $Text.Replace($Before, $After)
}
$mutations = [ordered]@{
    'legacy16-compat-lost' = @('BitConverter.ToUInt16(encoded, 4) == 16', 'BitConverter.ToUInt16(encoded, 4) == 12',
        'current framing accepts actual format 16')
    'winchester-tail-lost' = @('WriteNpcWinchesterGames(writer, journal.npcWinchesterGames);', '',
        'Winchester nonempty tail retained')
    'reward-equipment-lost' = @('WriteNpcContributions(writer, journal.npcContributions);',
        'WriteNpcContributions(writer, new List<NpcContribution>());', 'contribution count retained')
    'winchester-chest-lost' = @('WriteNpcWinchesterChest(writer, game.rewardChest);', 'WriteNpcWinchesterChest(writer, null);',
        'Winchester nonempty reward chest retained')
    'truncated-payload-accepted' = @('RequireRecovery(stream.Position == stream.Length, "Unexpected recovery journal suffix.");', '',
        'valid framing does not hide unexpected payload suffix')
    'target-mask-unchecked' = @('game.hits == NpcWinchesterBitCount(game.targetMask)', 'true',
        'inconsistent target mask rejected')
    'shop-state-lost' = @('WriteNpcShopRecovery(writer, journal.shop);', 'WriteNpcShopRecovery(writer, null);',
        'shop presence retained')
    'gunsling-reward-lost' = @('byte[] ground = task.groundState == null ? new byte[0] : EncodePickupState(task.groundState);',
        'byte[] ground = new byte[0];', 'Gunsling task and nonempty ground reward retained')
    'cold-database-lookup' = @('RequireRecovery(saved.template <= 5',
        'RequireRecovery(PickupObjectDatabase.GetById(67) != null && saved.template <= 5',
        'cold database decoder performs no lookups')
    'ground-rat-ignore-lost' = @('writer.Write(item.ignoredByRat);', 'writer.Write(false);',
        'ground ignoredByRat retained combination')
    'ground-rat-clear-lost' = @('writer.Write(item.clearIgnoredByRatOnPickup);', 'writer.Write(false);',
        'ground clearIgnoredByRatOnPickup retained combination')
    'waiting-remainder-lost' = @('writer.Write(game.waitingRemaining);', 'writer.Write(0f);',
        'Winchester waiting remainder retained Waiting')
    'shot-section-lost' = @('WriteNpcWinchesterShots(writer, game.shotsInFlight);',
        'writer.Write(0);', 'nonempty Winchester shots retained')
    'shot-last-unchecked' = @('shots.FindAll(shot => shot.last).Count <= 1', 'true',
        'multiple last shots rejected')
    'shot-range-unchecked' = @('IsFinite(shot.range) && shot.range > 0f', 'true',
        'invalid shot range rejected')
    'gunsoul-tail-lost' = @('WriteGunSoulRecovery(writer, journal.gunSoul);', 'WriteGunSoulRecovery(writer, null);',
        'GunSoul waiting, cap and personal sequence retained')
}
$report = [ordered]@{
    status = 'NOT_RUN'; sourceDirectory = $project; sourceRevision = $(if ($revision) { $revision } else { 'WORKTREE' })
    sourceHead = (& git -C $project rev-parse HEAD); fixtureHead = (& git -C $PSScriptRoot rev-parse HEAD)
    fixtureDirectory = $PSScriptRoot; outputDirectory = $output; purpose = 'bounded-schema-independent-execution'
    historicalWriters = @(@{version=12;commit='6560220d'}, @{version=13;commit='8eb412c9'},
        @{version=14;commit='67600025'}, @{version=15;commit='8b15f254'},
        @{version=16;commit='576edd89'})
    runs = [Collections.Generic.List[object]]::new(); cleanup = 'NOT_RUN'
    nativeUnity = $false; nativePlayMaker = $false; realTransport = $false; window = 'NOT_USED'
    boundaries = @('Each historical namespace executes that commit complete journal writer, validator, nested codecs and file framing. No current payload is trimmed or relabeled as legacy.'
        'CJ16 and CJ17 execute their complete journal writers and readers; CJ12-CJ14 history remains accepted, CJ15 is explicitly rejected, and CJ16/CJ17 are accepted. Current full journal, inventory, pickups, vitals, contributions/reward evidence, trade, jail, Gunsling, Ox, Gun Soul, shop and Winchester codecs execute from SourceDirectory in writer order.'
        'Cold pickup database lookups are counted and return null; decoding must not query it. Ground rat flags exercise all four independent boolean combinations.'
        'Unity/runtime references are data-only placeholders. No capture/restore behavior, random reward generation, physics, Harmony installation, saves, Steam or UDP executes.'
        'Existing product framing checksum executes; no new identity hash assertions. Current HCP16 framing uses an opaque payload only.')
}
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$historicalLibrary = Join-Path $output 'HistoricalWriters.dll'
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    if (-not $scratch.Contains($path)) { $scratch.Add($path) }
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Wait-Owned([Diagnostics.Process]$Process) {
    $limit = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while (-not $Process.WaitForExit(1000)) {
        if ([DateTime]::UtcNow -ge $limit) { $Process.Kill(); $Process.WaitForExit(); throw 'CHILD_TIMEOUT' }
    }
    $Process.WaitForExit()
    return $Process.ExitCode
}
function Run-Variant([string]$Name, [string]$Product, [string[]]$SupportFiles) {
    $expected = ''
    if ($Name -ne 'none') {
        $change = $mutations[$Name]
        $Product = Replace-Once $Product $change[0] $change[1]
        $expected = $change[2]
    }
    $source = Write-Scratch ($Name + '-product.cs') $Product
    $exe = Join-Path $output ($Name + '.exe'); $scratch.Add($exe)
    $response = Write-Scratch ($Name + '.rsp') ((@('/nologo', '/utf8output', '/codepage:65001',
        '/langversion:5', '/optimize-', '/main:EtgMultiplayer.EtgMultiplayerPlugin', '/r:System.dll', '/r:System.Core.dll',
        ('/r:' + $historicalLibrary),
        ('/out:' + $exe), $source) + $SupportFiles | ForEach-Object { '"' + $_ + '"' }) -join "`n")
    $entry = [ordered]@{name=$Name;compileExit=$null;testExit=$null;cases=$null;checks=$null;failures=$null;errors=$null;
        expectedFailure=$expected;rejected=$false}
    $report.runs.Add($entry)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = Start-Process -FilePath $compiler -ArgumentList ('/noconfig "@' + $response + '"') -WindowStyle Hidden -PassThru `
        -WorkingDirectory $output -RedirectStandardOutput (Join-Path $output ($Name + '-compile.log')) `
        -RedirectStandardError (Join-Path $output ($Name + '-compile.err.log'))
    $processes.Add($compile); $entry.compileExit = Wait-Owned $compile
    if ($entry.compileExit -ne 0) {
        Get-Content -LiteralPath (Join-Path $output ($Name + '-compile.log'))
        throw "COMPILE_FAILED: $Name"
    }
    $test = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -WorkingDirectory $output `
        -RedirectStandardOutput (Join-Path $output ($Name + '.log')) -RedirectStandardError (Join-Path $output ($Name + '.err.log'))
    $processes.Add($test); $entry.testExit = Wait-Owned $test
    $log = [IO.File]::ReadAllText((Join-Path $output ($Name + '.log')))
    $summary = [regex]::Match($log, '(?m)^NPC-WINCHESTER-SCHEMA cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false\r?$')
    if (-not $summary.Success) { throw "SUMMARY_MISSING: $Name" }
    $entry.cases = [int]$summary.Groups[1].Value; $entry.checks = [int]$summary.Groups[2].Value
    $entry.failures = [int]$summary.Groups[3].Value; $entry.errors = [int]$summary.Groups[4].Value
    Write-Output "$Name $($summary.Value)"
    $log -split '\r?\n' | Where-Object { $_ -match '^(FAIL|ERROR) ' } | Write-Output
    if ($entry.errors -ne 0 -or $entry.checks -eq 0 -or $entry.cases -eq 0 -or $entry.testExit -notin @(0, 1)) {
        throw "RUNTIME_ERROR: $Name"
    }
    if ($Name -eq 'none') {
        if ($entry.testExit -ne 0 -or $entry.failures -ne 0) { throw 'POSITIVE_BEHAVIOR_FAILURE' }
    } else {
        $expectedFailures = @($log -split '\r?\n' | Where-Object {
            $_.StartsWith('FAIL ') -and $_.Contains($expected)
        })
        $entry.rejected = $entry.testExit -eq 1 -and $entry.failures -gt 0 -and $expectedFailures.Count -gt 0
        if (-not $entry.rejected) { throw "MUTATION_NOT_BEHAVIORALLY_REJECTED: $Name" }
    }
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$failure = $null
Write-Output "NPC_WINCHESTER_SCHEMA_OUTPUT=$output"
try {
    $supportFiles = [Collections.Generic.List[string]]::new()
    foreach ($fixture in @('NpcWinchesterSchemaFixture.cs')) {
        $supportFiles.Add((Write-Scratch $fixture ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $fixture)))))
    }
    foreach ($name in @('GunslingChallengeType.cs', 'PlayableCharacters.cs', 'ChallengeModeType.cs', 'GungeonFlags.cs')) {
        $supportFiles.Add((Write-Scratch $name ([IO.File]::ReadAllText((Join-Path $native $name)))))
    }
    $direction = Type-Text ([IO.File]::ReadAllText((Join-Path $native 'Dungeonator/DungeonData.cs'))) 'Direction'
    $currency = Type-Text ([IO.File]::ReadAllText((Join-Path $native 'ShopItemController.cs'))) 'ShopCurrencyType'
    $supportFiles.Add((Write-Scratch 'ShopEnums.cs' ('namespace Dungeonator { public class DungeonData { ' + $direction +
        '}} public class ShopItemController { ' + $currency + '}')))
    $wholeSources = @('src/NpcTradeLedger.cs', 'src/EtgMultiplayerMeterWire.cs', 'src/EtgMultiplayerProjectileWire.cs')
    foreach ($legacy in $report.historicalWriters) {
        $unit = Product-Unit $legacy.version $legacy.commit
        $namespace = 'EtgMultiplayerLegacy' + $legacy.version
        $supportFiles.Add((Write-Scratch ($namespace + '.cs') ($unit -replace '\bEtgMultiplayer\b', $namespace)))
        $full = @($wholeSources)
        if ($legacy.version -ge 15) { $full += 'src/EtgMultiplayerNpcOxSourceWire.cs' }
        foreach ($file in $full) {
            $text = Read-Source $file $legacy.commit
            $supportFiles.Add((Write-Scratch ($namespace + '-' + [IO.Path]::GetFileName($file)) ($text -replace '\bEtgMultiplayer\b', $namespace)))
        }
    }
    $scratch.Add($historicalLibrary)
    $legacyResponse = Write-Scratch 'historical.rsp' ((@('/nologo', '/utf8output', '/codepage:65001',
        '/langversion:5', '/target:library', '/r:System.dll', '/r:System.Core.dll', ('/out:' + $historicalLibrary)) +
        $supportFiles.ToArray() | ForEach-Object { '"' + $_ + '"' }) -join "`n")
    $legacyCompiler = Start-Process -FilePath (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe') `
        -ArgumentList ('/noconfig "@' + $legacyResponse + '"') -WindowStyle Hidden -PassThru -WorkingDirectory $output `
        -RedirectStandardOutput (Join-Path $output 'historical-compile.log') -RedirectStandardError (Join-Path $output 'historical-compile.err.log')
    $processes.Add($legacyCompiler)
    $report.historicalCompileExit = Wait-Owned $legacyCompiler
    if ($report.historicalCompileExit -ne 0) {
        Get-Content -LiteralPath (Join-Path $output 'historical-compile.log')
        throw 'HISTORICAL_WRITERS_COMPILE_FAILED'
    }
    $supportFiles.Clear()
    $supportFiles.Add((Write-Scratch 'NpcWinchesterSchemaTests.cs' $testText))
    foreach ($file in ($wholeSources + 'src/EtgMultiplayerNpcOxSourceWire.cs')) {
        $supportFiles.Add((Write-Scratch ([IO.Path]::GetFileName($file)) (Read-Source $file $revision)))
    }
    $current = Product-Unit 17 $revision
    $variants = if ($IncludeMutations) { @('none') + @($mutations.Keys) } else { @($Mutation) }
    foreach ($variant in $variants) { Run-Variant $variant $current $supportFiles.ToArray() }
    $report.status = 'PASS'
} catch {
    $failure = $_; $report.status = 'ERROR'; $report.runnerError = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) { if (-not $process.HasExited) { throw 'OWNED_PROCESS_RUNNING' } }
        Assert-NoReparse $output
        if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or (Get-Acl -LiteralPath $output).Owner -ne $owner) {
            throw 'CLEANUP_PATH_OR_OWNER_CHANGED'
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMERS' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer -or (Get-Acl -LiteralPath $path).Owner -ne $owner) {
                    throw 'SCRATCH_OWNER_OR_TYPE_CHANGED'
                }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'; $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_WINCHESTER_SCHEMA_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
