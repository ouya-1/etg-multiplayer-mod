#requires -Version 7.0
param([string]$Revision)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $env:TEMP ('etgm-pr10-table-' + [guid]::NewGuid().ToString('N'))
"output=$out"
$null = New-Item -ItemType Directory -Path $out
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
function Read-Source($file) {
    if (!$Revision) { return [IO.File]::ReadAllText((Join-Path $root "src/$file.cs")) }
    $lines = git -C $root show "${Revision}:src/$file.cs"
    if ($LASTEXITCODE) { throw "Missing $file at $Revision" }
    $lines -join "`n"
}
function Get-Plugin($file) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Source $file)).GetRoot()
    ($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Members
}
function Select-Members($members, $selection) {
    $names = $selection -split ' '
    foreach ($node in $members) {
        if ($node.Identifier.ValueText -cin $names -or @($node.Declaration.Variables | Where-Object { $_.Identifier.ValueText -cin $names }).Count) { $node.ToString() }
    }
}
$active = Get-Plugin EtgMultiplayerActiveEffects
$envMembers = Get-Plugin EtgMultiplayerEnvironment
$parts = @(Select-Members $active 'ActiveProfileRoomObject ActiveItemWireId ReadActiveItem BuildActiveItemRequest PendingActiveItemRequest MsgActiveItemUse ActiveItemRetryInterval ActiveItemUseDatagramSize ActiveItemRequestFlagsOffset ActiveItemProfileOffset pendingRoomObjectCell lastActiveItemRequestByProfile lastActiveItemRequestPacket activeItemRoomObjectRefused activeItemRoomObjectAccepted activeItemRoomObjectSlot activeItemRoomObjectAt activeItemRoomObjectFacts')
# Execute the production profile 9 branch without simulating the other active-item families.
$execute = $active | Where-Object { $_.Identifier.ValueText -ceq 'ExecuteAuthoritativeActiveProfile' }
$branch = @($execute.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'profile == ActiveProfileRoomObject' })
if ($branch.Count -ne 1) { throw 'Missing profile 9 execution branch' }
$parts += 'private Vector2 ExecuteTable(int slot, int itemId, PlayerItem item, byte profile, Vector2 origin, out bool applied) { applied=true;' + $branch[0].ToString() + ' throw new NotSupportedException(); }'
$parts += Select-Members $envMembers 'SpawnFoldingTableAuthoritative TrySpawnFoldingTable ReadFoldingTableSource FindNearestTable PublishFoldingTable BuildEnvironmentStatePacket PublishEnvironmentState HandleEnvironmentState DrainEnvironmentReplays FoldingTablePrePrefix FoldingTablePostfix tablesBeforeFoldingEffect ComputeEnvironmentId TableId ReindexTableAfterMove IndexEnvironmentObject environmentTableIdByInstance environmentTableReindexes environmentIndex environmentIndexMissingUntil environmentStates EnvironmentState MsgEnvironmentState EnvironmentPacketSize EnvironmentFlipDirectionOffset EnvironmentMinor EnvironmentMajor EnvironmentObject EnvironmentChest EnvironmentTrap EnvironmentTableSpawn EnvironmentSpawned EnvironmentAlive EnvironmentBroken EnvironmentOpened EnvironmentTriggered EnvironmentColumn EnvironmentColumnCracked environmentColumnRegressions EnvironmentReplayAllowed DeferEnvironmentReplay ClearPendingEnvironmentReplay EnvironmentReplayEpisodeClear EnvironmentReplayEpisodeExhausted pendingEnvironmentReplays pendingEnvironmentStates pendingEnvironmentReplayAttempts pendingEnvironmentReplayFirstAt pendingEnvironmentReplayAt pendingEnvironmentReplayDeferredAt pendingEnvironmentReplayEpoch pendingEnvironmentReplayFloor EnvironmentReplayRetrySeconds EnvironmentIndexCapacity EnvironmentReplaysPerFrame EnvironmentReplayGiveUpLogCap EnvironmentTerminalReplayRetrySeconds EnvironmentReplayAttemptWindowSeconds EnvironmentReplayMaxAttempts environmentReplaysThisFrame environmentReplaysDeferred environmentReplaysPendingMax environmentReplaysStale environmentReplaysGaveUp environmentReplaysGiveUpLogged EnvironmentScanAllowed EnvironmentScansPerFrame environmentScansThisFrame environmentScanBudgetHits ResetEnvironmentScanBudget'
$product = Join-Path $out Product.cs
[IO.File]::WriteAllText($product, 'using System; using System.Reflection; using System.Collections.Generic; namespace EtgMultiplayer { partial class EtgMultiplayerPlugin {' + ($parts -join "`n") + '}}')
$sources = foreach ($name in 'EtgMultiplayerCompatPickups','EtgMultiplayerCompatCatalogHello','EtgMultiplayerCompatWireMap','EtgMultiplayerProjectileWire') {
    $path = Join-Path $out "$name.cs"; [IO.File]::WriteAllText($path,(Read-Source $name)); $path
}
$exe = Join-Path $out FoldingTables.exe
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /nowarn:0649,0169,0414 "/out:$exe" @sources $product (Join-Path $PSScriptRoot CompatConsumableTypes.cs) (Join-Path $PSScriptRoot CompatFoldingTableTests.cs)
if ($LASTEXITCODE) { throw 'Fixture did not compile. Not a behavioral result.' }
'compiled=OK'
& $exe; exit $LASTEXITCODE
