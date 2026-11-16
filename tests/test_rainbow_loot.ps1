param(
    [string]$SourceDirectory = '',
    [switch]$WithoutChoiceCommit,
    [switch]$WithoutExactMenu,
    [switch]$WithLegacyPersonalLootFailure,
    [switch]$LegacyOwnerTracking,
    [switch]$LegacyRewardToken,
    [string]$ParserDirectory = '',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = Split-Path -Parent $PSScriptRoot
$source = if ($SourceDirectory) { [IO.Path]::GetFullPath($SourceDirectory) } else { Join-Path $project 'src' }
$parser = if ($ParserDirectory) { [IO.Path]::GetFullPath($ParserDirectory) } else { Join-Path (Split-Path -Parent $project) 'multiplayer_mod\tools\sync_audit\bin\Debug\net8.0' }
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $parser $name) }
$projection = [Text.StringBuilder]::new("using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Text; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
$members = [ordered]@{
    'EtgMultiplayerPickupState.cs' = @('PickupState', 'MaxPickupStateBytes', 'PickupStateMinimum', 'PassivePickedThisRun', 'ActivePickedThisRun', 'EquipmentKind', 'CapturePickupState', 'CapturePickupStateCore', 'EncodePickupState', 'DecodePickupState')
    'EtgMultiplayerPickups.cs' = @('NetPickup', 'LocalDrop', 'PendingDrop', 'PickupOutcome', 'MsgPickupClaim', 'MsgPickupRemove', 'MsgPickupReject', 'PickupHeaderSize', 'netPickupsById', 'netPickupsByObject', 'pendingLocalDrops', 'pendingDrops', 'seenDropKeys', 'pendingPickupSpawns', 'pickupSpawnRetryAt', 'pickupDefinitionsLogged', 'pickupSpawnFailuresLogged', 'pickupSpawnCursor', 'pickupSnapshotTimer', 'completedPickupGrants', 'retiredPickupObjects', 'pickupOutcomes', 'deferredPickupOutcomes', 'RegisterOwnedHostPickup', 'TrackPickup', 'BuildPickupMessage', 'BuildPickupControl', 'FilterEquipmentPickup', 'HandlePickupClaim', 'CommitHostPickup', 'UnregisterPickup', 'ClearPickupState', 'ResetPickupSession')
    'EtgMultiplayerWorldLoot.cs' = @('PersonalLootTemplate', 'PersonalLootTemplateCapacity', 'personalLootTemplates', 'personalRewardRolls', 'personalLootSequence', 'bossRewardRooms', 'convertedBossPedestals', 'personalBossLootCreated', 'personalWorldLootCreated', 'personalLootTemplateDrops', 'personalLootBackfilled', 'RollPersonalRewardState', 'RolledForAnySlot', 'RollRewardPickupId', 'RegisterPersonalWorldLoot', 'BossPedestalContentsPostfix', 'MaterializePersonalLoot', 'BackfillPersonalLootForLateJoins', 'ClearWorldLootState')
    'EtgMultiplayerSharing.cs' = @('publishedPickupIds', 'shareKeyConsumed', 'ShowPublishedPickup', 'CommitPickupSharing')
}
$extracted = @()
$mutations = 0
$legacyOwnerTrackingBase = '2a6a22854dfa64a4310176d88fb75cfce2efef9d'
$legacyOwnerTrackingMembers = @('PersonalLootTemplate', 'MaterializePersonalLoot', 'BackfillPersonalLootForLateJoins')
$legacyOwnerTree = $null
if ($LegacyOwnerTracking) {
    $legacyOwnerSource = @(& git -C $project show "${legacyOwnerTrackingBase}:src/EtgMultiplayerWorldLoot.cs")
    if ($LASTEXITCODE -ne 0) { throw 'LEGACY_OWNER_SOURCE_UNAVAILABLE' }
    $legacyOwnerTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($legacyOwnerSource -join "`n"))
}
$legacyRewardTokenBase = '2fc7b4e842a2b9f19dd7ee3c974685076b4c82db'
$legacyRewardTokenMembers = @('PersonalLootTemplate', 'RegisterPersonalWorldLoot', 'BossPedestalContentsPostfix')
$legacyRewardTree = $null
if ($LegacyRewardToken) {
    $legacyRewardSource = @(& git -C $project show "${legacyRewardTokenBase}:src/EtgMultiplayerWorldLoot.cs")
    if ($LASTEXITCODE -ne 0) { throw 'LEGACY_REWARD_TOKEN_SOURCE_UNAVAILABLE' }
    $legacyRewardTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($legacyRewardSource -join "`n"))
}
foreach ($entry in $members.GetEnumerator()) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source $entry.Key)))
    foreach ($name in $entry.Value) {
        $memberTree = if ($LegacyOwnerTracking -and $entry.Key -ceq 'EtgMultiplayerWorldLoot.cs' -and $name -in $legacyOwnerTrackingMembers) { $legacyOwnerTree } else { $tree }
        if ($LegacyRewardToken -and $entry.Key -ceq 'EtgMultiplayerWorldLoot.cs' -and $name -in $legacyRewardTokenMembers -and
            -not ($LegacyOwnerTracking -and $name -ceq 'PersonalLootTemplate')) { $memberTree = $legacyRewardTree }
        $nodes = @($memberTree.GetRoot().DescendantNodes() | Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name
        })
        if (-not $nodes.Count) {
            $nodes = @($memberTree.GetRoot().DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1
            })
        }
        if ($nodes.Count -ne 1) { throw "SOURCE_MEMBER_NOT_UNIQUE $($entry.Key):$name" }
        $text = $nodes[0].ToFullString()
        if ($WithoutChoiceCommit -and $name -in @('CommitHostPickup', 'CommitPickupSharing')) {
            $before = $text
            $text = $text.Replace('if (slot <= MaxPeers) CommitRainbowChoice(entry);', '').Replace('CommitRainbowChoice(entry);', '')
            if ($text -ceq $before) { throw "CHOICE_MUTATION_NOT_APPLIED $name" }
            $mutations++
        }
        if ($WithLegacyPersonalLootFailure -and $name -ceq 'MaterializePersonalLoot') {
            $failures = @($nodes[0].DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'copy == null' -and
                @($_.Parent.DescendantNodes() | Where-Object {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'CreateOwnedSharedPickup'
                }).Count -eq 1
            })
            if ($failures.Count -ne 1) { throw 'PERSONAL_LOOT_FAILURE_MUTATION_NOT_UNIQUE' }
            $offset = $failures[0].Span.Start - $nodes[0].FullSpan.Start
            $text = $text.Remove($offset, $failures[0].Span.Length).Insert($offset,
                'if (copy == null) throw new InvalidOperationException("Could not instantiate a personal reward.");')
            $mutations++
        }
        if ($WithoutExactMenu -and $name -ceq 'MaterializePersonalLoot') {
            $conditionals = @($nodes[0].DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConditionalExpressionSyntax] -and $_.Condition.ToString() -ceq 'template.rainbowGroup != null'
            })
            if ($conditionals.Count -ne 1) { throw 'EXACT_MENU_MUTATION_NOT_UNIQUE' }
            $text = $text.Replace($conditionals[0].ToString(), 'RollPersonalRewardState(state, slot, template.token)')
            $mutations++
        }
        $null = $projection.AppendLine($text)
        $extracted += $entry.Key + ':' + $name
    }
}
$null = $projection.AppendLine('} }')
$root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path ([IO.Path]::GetFullPath($env:TEMP)) ('etgm534-clr-' + [guid]::NewGuid().ToString('N')) }
if (Test-Path -LiteralPath $root) { throw 'OUTPUT_EXISTS' }
$null = New-Item -ItemType Directory -Path $root
$outputOwner = (Get-Acl -LiteralPath $root).Owner
Write-Output "OUTPUT=$root"
$result = [ordered]@{ status = 'INCOMPLETE'; source = $source; members = $extracted;
    withoutChoiceCommit = $WithoutChoiceCommit.IsPresent; withoutExactMenu = $WithoutExactMenu.IsPresent; mutations = $mutations;
    withLegacyPersonalLootFailure = $WithLegacyPersonalLootFailure.IsPresent;
    legacyOwnerTracking = $LegacyOwnerTracking.IsPresent;
    legacyOwnerTrackingBase = if ($LegacyOwnerTracking) { $legacyOwnerTrackingBase } else { $null };
    legacyOwnerTrackingMembers = if ($LegacyOwnerTracking) { $legacyOwnerTrackingMembers } else { @() };
    legacyRewardToken = $LegacyRewardToken.IsPresent;
    legacyRewardTokenBase = if ($LegacyRewardToken) { $legacyRewardTokenBase } else { $null };
    legacyRewardTokenMembers = if ($LegacyRewardToken) { $legacyRewardTokenMembers } else { @() };
    nativeExecution = $false; fakeBoundaries = @('Unity objects/physics', 'native acquisition', 'database fixture', 'transport/publication', 'NPC hooks', 'note effect', 'pickup factory/null injection', 'pedestal placement/variant', 'coin pickup latch');
    compileExit = $null; testExit = $null; summary = $null; personalLootSummary = $null; ownerTrackingSummary = $null; rewardTokenSummary = $null; failedChecks = @(); error = $null; cleanup = 'NOT_ATTEMPTED' }
$generated = @((Join-Path $root 'projection.cs'), (Join-Path $root 'RainbowLootTests.exe'))
try {
    [IO.File]::WriteAllText($generated[0], $projection.ToString(), [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/target:exe', "/out:$($generated[1])", '/reference:System.dll', '/reference:System.Core.dll',
        $generated[0], (Join-Path $PSScriptRoot 'RainbowLootTests.cs'), (Join-Path $source 'EtgMultiplayerRainbowLoot.cs'))
    if ($LegacyOwnerTracking) { $arguments += '/define:LEGACY_OWNER_TRACKING' }
    $output = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
    $result.compileExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $root 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { $output; throw 'FIXTURE_COMPILE_FAILED' }
    $output = @(& $generated[1] 2>&1 | ForEach-Object { "$_" })
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $root 'test.log') -Encoding utf8NoBOM
    $output
    $result.summary = $output | Where-Object { $_ -match '^SUMMARY ' } | Select-Object -Last 1
    $result.personalLootSummary = $output | Where-Object { $_ -match '^PERSONAL_LOOT ' } | Select-Object -Last 1
    $result.ownerTrackingSummary = $output | Where-Object { $_ -match '^OWNER_TRACKING ' } | Select-Object -Last 1
    $result.rewardTokenSummary = $output | Where-Object { $_ -match '^REWARD_TOKEN ' } | Select-Object -Last 1
    $result.failedChecks = @($output | Where-Object { $_ -match '^FAIL ' })
    if (-not $result.summary) { throw 'FIXTURE_SUMMARY_MISSING' }
    if ($LegacyOwnerTracking -and -not $result.ownerTrackingSummary) { throw 'OWNER_TRACKING_SUMMARY_MISSING' }
    if ($LegacyRewardToken -and -not $result.rewardTokenSummary) { throw 'REWARD_TOKEN_SUMMARY_MISSING' }
    $result.status = if ($result.testExit -eq 0) { 'PASS' } else { 'FAILED' }
} catch { $result.error = $_.Exception.Message; Write-Output "ERROR=$($result.error)" }
finally {
    try {
        $fullRoot = [IO.Path]::GetFullPath($root).TrimEnd('\')
        $temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
        if (-not $fullRoot.StartsWith($temp + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_ESCAPES_TEMP' }
        $cursor = $fullRoot
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        if ((Get-Acl -LiteralPath $fullRoot).Owner -cne $outputOwner) { throw 'OUTPUT_OWNER_CHANGED' }
        foreach ($child in Get-ChildItem -LiteralPath $fullRoot -Recurse -Force) {
            if ($child.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_CHILD' }
        }
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (
                ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($fullRoot, [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($fullRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($live.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if (-not [IO.Path]::GetFullPath($path).StartsWith($fullRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'GENERATED_PATH_ESCAPES' }
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        $result.cleanup = 'REMOVED_GENERATED_ONLY'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    [IO.File]::WriteAllText((Join-Path $root 'result.json'), ($result | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    Write-Output "RESULT=$root\result.json cleanup=$($result.cleanup)"
}
if ($result.status -ne 'PASS') { exit 1 }
