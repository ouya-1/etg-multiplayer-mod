param(
    [string]$SourceDirectory = '',
    [string]$SourceRevision = '',
    [string]$ParserDirectory = '',
    [string]$OutputDirectory = '',
    [switch]$LegacyOutcomeEligibility
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = Split-Path -Parent $PSScriptRoot
$source = if ($SourceDirectory) { [IO.Path]::GetFullPath($SourceDirectory) } else { Join-Path $project 'src' }
$sourceProject = Split-Path -Parent $source
$parser = if ($ParserDirectory) { [IO.Path]::GetFullPath($ParserDirectory) } else { $PSHOME }
$legacyRevision = '2fc7b4e842a2b9f19dd7ee3c974685076b4c82db'
$legacyMembers = @('CommitHostPickup', 'ReleaseDepartedSeat', 'SendPickupOutcomePacket')
$legacySpread = @('spreadAmmoTeammateApplies', 'spreadAmmoGunsRefilled', 'ApplySpreadAmmoToTeammate')
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $parser $assembly)
}
$members = [ordered]@{
    'EtgMultiplayerPickupState.cs' = @('PickupState', 'MaxPickupStateBytes', 'PickupStateMinimum', 'EncodePickupState', 'DecodePickupState',
        'PickupStateEncodedSize', 'TryMetronomeLayout', 'TryMetronomeGun', 'EncodePickupStateCore', 'DecodePickupStateCore')
    'EtgMultiplayerPickups.cs' = @('MsgPickupDrop', 'MsgPickupSpawn', 'MsgPickupClaim', 'MsgPickupRemove', 'MsgPickupAck', 'MsgPickupReject',
        'PickupHeaderSize', 'PickupSpawnLength', 'PickupRetryInterval', 'NetPickup', 'LocalDrop', 'PendingDrop', 'PickupOutcome',
        'netPickupsById', 'netPickupsByObject', 'pendingLocalDrops', 'pendingDrops', 'pendingPickupSpawns', 'pickupSpawnRetryAt',
        'pickupDefinitionsLogged', 'pickupSpawnFailuresLogged', 'pickupSpawnCursor', 'pickupDiagAt', 'pickupOutcomes',
        'scratchLocalDropSnapshot', 'scratchPendingDropSnapshot', 'deferredPickupOutcomes', 'DeferredPickupOutcomesPerFrame',
        'pickupOutcomesDeferred', 'pickupOutcomeDeferPeak', 'pickupOutcomeWaits', 'pickupOutcomeWaitPeak', 'completedPickupGrants',
        'retiredPickupObjects', 'nextPickupNetId', 'nextDropId', 'pickupSnapshotTimer', 'TrackPickup', 'BuildPickupMessage',
        'IsCompletePickupStatePacket', 'ReadPickupMessage', 'BuildPickupControl', 'HandlePickupClaim', 'CommitHostPickup',
        'UnregisterPickup', 'HandlePickupRemove', 'RemovePendingRetract', 'EnqueueDeferredPickupOutcome', 'DrainDeferredPickupOutcomes',
        'FinishClientPickupOutcome', 'HandlePickupAck', 'TickSharedPickups', 'ClearPickupState', 'ResetPickupSession',
        'PickupWait', 'PickupWaitTtl', 'PickupOutcomeRecoveryInterval', 'PickupOutcomeCapacity', 'QueuePickupOutcome',
        'pickupOutcomeRecovery', 'pickupOutcomeRecoveryTurn', 'pickupOutcomeScene', 'ClearDeferredPickupOutcomes',
        'ClearFloorPickupAcquisitions', 'scratchPendingRetracts', 'pickupOutcomeCursor', 'PickupOutcomeSweepPerTick',
        'pendingRecoveryPickupAcks', 'AcknowledgeDurablePickupGrants', 'pendingDropCursor')
    'EtgMultiplayerReconnect.cs' = @('MarkClientRecoveryDirty')
    'EtgMultiplayerMod.cs' = @('BuildPacket', 'WritePacketHeader')
    'EtgMultiplayerIdentity.cs' = @('ParticipantForSlot')
    'EtgMultiplayerSession.cs' = @('ReleaseDepartedSeat')
    'EtgMultiplayerSellPresentation.cs' = @('SellPickupPresentation', 'sellPickupPresentations')
    'EtgMultiplayerSellDelivery.cs' = @('sellPickupRemovals', 'SendPickupOutcomePacket', 'DeferSellPickupRemoval')
}
$projection = [Text.StringBuilder]::new('using System; using System.Collections.Generic; using System.IO; using System.Text; using UnityEngine; using Dungeonator; using PeerHandle = System.Int32; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$extracted = @()
if ($SourceRevision) {
    $oldLoot = @(& git -C $sourceProject show "${SourceRevision}:src/EtgMultiplayerWorldLoot.cs")
    if ($LASTEXITCODE -ne 0) { throw 'SOURCE_REVISION_UNAVAILABLE EtgMultiplayerWorldLoot.cs' }
    if (($oldLoot -join "`n").Contains('private void ApplySpreadAmmoToTeammate(')) {
        $members['EtgMultiplayerWorldLoot.cs'] = $legacySpread
    }
}
$legacyObserver = $null
if ($LegacyOutcomeEligibility) {
    $members['EtgMultiplayerWorldLoot.cs'] = $legacySpread
    $legacyMembers += $legacySpread
    $text = @(& git -C $project show "${legacyRevision}:src/EtgMultiplayerPickups.cs")
    if ($LASTEXITCODE -ne 0) { throw 'LEGACY_REVISION_UNAVAILABLE pickup observer' }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($text -join "`n"))
    $legacyFinish = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'FinishClientPickupOutcome'
    })
    if ($legacyFinish.Count -ne 1) { throw 'LEGACY_FINISH_NOT_UNIQUE' }
    $observer = @($legacyFinish[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
            $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression.Expression.ToString() -ceq 'ApplySpreadAmmoToTeammate'
    })
    if ($observer.Count -ne 1) { throw 'LEGACY_OBSERVER_NOT_UNIQUE' }
    $legacyObserver = $observer[0].ToString()
}
foreach ($file in @($members.Keys)) {
    if ($LegacyOutcomeEligibility -and $file -eq 'EtgMultiplayerWorldLoot.cs') {
        $sourceText = ''
    } elseif ($SourceRevision) {
        $sourceText = @(& git -C $sourceProject show "${SourceRevision}:src/$file")
        if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_UNAVAILABLE $file" }
        $sourceText = $sourceText -join "`n"
    } else { $sourceText = [IO.File]::ReadAllText((Join-Path $source $file)) }
    if ($file -eq 'EtgMultiplayerPickups.cs') {
        if ($sourceText.Contains('private readonly List<NetPickup> scratchPickupSnapshot')) {
            $members[$file] += 'scratchPickupSnapshot'
        }
        if ($sourceText.Contains('class DropReceiptWindow')) {
            $members[$file] += @('DropReceiptWindow', 'DropReceiptWindowSize', 'dropReceiptWindows', 'PickupOutstandingCapacity',
                'PickupGrantJournalCapacity', 'pickupOutcomeCapacityBlocked')
        } else { $members[$file] += @('seenDropKeys', 'archivedDropReceipts') }
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText)
    $legacyTree = $null
    if ($LegacyOutcomeEligibility -and @($members[$file] | Where-Object { $_ -in $legacyMembers }).Count) {
        $legacyText = @(& git -C $project show "${legacyRevision}:src/$file")
        if ($LASTEXITCODE -ne 0) { throw "LEGACY_REVISION_UNAVAILABLE $file" }
        $legacyTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($legacyText -join "`n"))
    }
    foreach ($name in $members[$file]) {
        $memberTree = if ($LegacyOutcomeEligibility -and $name -in $legacyMembers) { $legacyTree } else { $tree }
        $nodes = @($memberTree.GetRoot().DescendantNodes() | Where-Object {
            (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1)
        })
        if ($nodes.Count -ne 1) { throw "SOURCE_MEMBER_NOT_UNIQUE ${file}:$name" }
        $member = $nodes[0].ToFullString()
        if ($legacyObserver -and $name -eq 'FinishClientPickupOutcome') {
            $anchor = 'DestroyGroundPickup(outcome.localPickup, "claim-lost");'
            if ([regex]::Matches($member, [regex]::Escape($anchor)).Count -ne 1) { throw 'OBSERVER_ANCHOR_NOT_UNIQUE' }
            $member = $member.Replace($anchor, "$legacyObserver`n                $anchor")
        }
        $null = $projection.AppendLine($member)
        $extracted += $file + ':' + $name
    }
}
$null = $projection.AppendLine('}}')
$root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path ([IO.Path]::GetTempPath()) ('etgm1172-outcome-' + [guid]::NewGuid().ToString('N'))
}
$root = $root.TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($root) -ne $tempRoot) { throw 'OUTPUT_NOT_EXCLUSIVE_TEMP' }
if (Test-Path -LiteralPath $root) { throw 'OUTPUT_EXISTS' }
$cursor = $tempRoot
while ($cursor) {
    if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
    $cursor = [IO.Path]::GetDirectoryName($cursor)
}
$null = New-Item -ItemType Directory -Path $root
$owner = (Get-Acl -LiteralPath $root).Owner
$generated = @((Join-Path $root 'Projection.cs'), (Join-Path $root 'PickupOutcomeEligibilityTests.exe'))
$result = [ordered]@{
    status = 'INCOMPLETE'; source = $source; sourceRevision = $SourceRevision;
    legacyOutcomeEligibility = $LegacyOutcomeEligibility.IsPresent;
    legacyRevision = if ($LegacyOutcomeEligibility) { $legacyRevision } else { $null };
    legacyMembers = if ($LegacyOutcomeEligibility) { $legacyMembers } else { @() };
    members = $extracted; compileExit = $null; testExit = $null; summary = $null; checks = $null; failures = $null;
    failedChecks = @(); error = $null; negativeControlDetected = $false; nativeExecution = $false;
    fakeBoundaries = @('Unity object lifecycle', 'transport delivery sink', 'equipment acquisition counter',
        'player inventory Gun GainAmmo/reload sink', 'database ammo percentage', 'recovery persistence result',
        'seat reconnect setup and timeout connection removal', 'sale animation readiness', 'unrelated session cleanup');
    cleanup = 'NOT_ATTEMPTED'
}
Write-Output "OUTPUT=$root"
try {
    [IO.File]::WriteAllText($generated[0], $projection.ToString(), [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/target:exe', "/out:$($generated[1])",
        '/reference:System.dll', '/reference:System.Core.dll', $generated[0], (Join-Path $PSScriptRoot 'PickupOutcomeEligibilityTests.cs'),
        (Join-Path $source 'EtgMultiplayerProjectileWire.cs'))
    $compile = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $root 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw 'FIXTURE_COMPILE_FAILED' }
    $output = @(& $generated[1] 2>&1 | ForEach-Object { "$_" })
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $root 'test.log') -Encoding utf8NoBOM
    $output
    $result.failedChecks = @($output | Where-Object { $_ -match '^FAIL ' })
    $errors = @($output | Where-Object { $_ -match '^ERROR ' })
    if ($errors.Count) { throw ($errors -join "`n") }
    $result.summary = $output | Where-Object { $_ -match '^OUTCOME_ELIGIBILITY checks=\d+ failures=\d+$' } | Select-Object -Last 1
    if (-not $result.summary) { throw 'OUTCOME_SUMMARY_MISSING' }
    $summary = [regex]::Match($result.summary, 'checks=(\d+) failures=(\d+)')
    $result.checks = [int]$summary.Groups[1].Value
    $result.failures = [int]$summary.Groups[2].Value
    if ($result.failures -ne $result.failedChecks.Count -or
        ($result.testExit -eq 0) -ne ($result.failures -eq 0) -or $result.testExit -notin @(0, 1)) { throw 'OUTCOME_RESULT_INCONSISTENT' }
    $result.status = if ($result.failures -eq 0) { 'PASS' } else { 'FAILED' }
    if ($LegacyOutcomeEligibility) {
        $requiredFailures = @(
            'FAIL explicit leave same Guid rejoin does not regain the old equipment after grant reset',
            'FAIL new Guid reusing a slot does not receive old spread ammo'
        )
        $result.negativeControlDetected = @($requiredFailures | Where-Object { $_ -notin $result.failedChecks }).Count -eq 0
        if (-not $result.negativeControlDetected) { throw 'LEGACY_CONTROL_DID_NOT_REPRODUCE_GRANTS' }
    }
} catch { $result.status = 'ERROR'; $result.error = $_.Exception.Message; Write-Output "ERROR=$($result.error)" }
finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($root)) -ne $tempRoot) { throw 'OUTPUT_ESCAPES_TEMP' }
        $cursor = $root
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        if ((Get-Acl -LiteralPath $root).Owner -cne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($live.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $root) { throw 'GENERATED_PATH_ESCAPES' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'GENERATED_REPARSE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $result.cleanup = 'GENERATED_REMOVED_LOGS_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    [IO.File]::WriteAllText((Join-Path $root 'result.json'), ($result | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    Write-Output "RESULT=$root\result.json"
}
if ($result.status -ne 'PASS') { exit 1 }
