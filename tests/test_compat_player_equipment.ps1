#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$src = Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path src
$out = Join-Path $env:TEMP ('etgm-pr07-equipment-' + [guid]::NewGuid().ToString('N'))
"output=$out"
$null = New-Item -ItemType Directory -Path $out
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
function Read-Syntax($path) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot() }
function Get-Plugin($root) { $root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } }
# The legacy suite has its own evolving native stubs. Use the PR06 fixture version for both
# control and candidate; all product inputs including the map are read ONLY from SourceRoot/src.
function Read-LegacyBoundary([string]$name) {
    $lines = & git -C $PSScriptRoot show "1356d2c1:tests/$name"
    if ($LASTEXITCODE) { throw "Missing PR06 fixture: $name" }
    return $lines -join "`n"
}
$ast = [Management.Automation.Language.Parser]::ParseInput((Read-LegacyBoundary test_active_item_authority.ps1), [ref]$null, [ref]$null)
$lists = $ast.FindAll({param($a) $a -is [Management.Automation.Language.HashtableAst] -and $a.KeyValuePairs[0].Item1.Value -ceq 'EtgMultiplayerActiveEffects.cs'}, $true)
if ($lists.Count -ne 1) { throw 'Missing active authority product member list.' }
$parts = $lists[0].SafeGetValue()
$parts['EtgMultiplayerActiveEffects.cs'] += ('lifeOrbAckRing lifeOrbAckCursor IsManagedActiveProfile ActiveItemWireId ReadActiveItem SendCorpseBlastFx HandleCorpseBlastFx MsgCorpseBlastFx CorpseBlastFxHeader CorpseBlastFxPointSize CorpseBlastFxMaxPoints CorpseBlastFxFlagShield CorpseBlastFxFlagBullet corpseBlastPoints corpseBlastDirections corpseBlastFlags corpseBlastFxSent corpseBlastSynergyBulletsPresented' -split ' ')
$parts['EtgMultiplayerCorpses.cs'] = 'CorpsePositionScale QuantiseCorpsePosition QuantiseCorpseDirection' -split ' '
$parts['EtgMultiplayerVitals.cs'] = 'SelfEquipText PlayerVitals BuildVitalsReportPacket AcceptVitalsReport AcceptPlayerVitals AssembleVitalsEquipment BroadcastPlayerVitals HandleVitalsSnapshot WriteVitalsCore ReadVitalsCore WriteVitalsNetworkRecord ReadVitalsNetworkRecord MsgVitalsReport MsgVitalsSnapshot VitalsCoreSize VitalsRecordSize VitalsEquipBytes VitalsPagesPerTick vitalsReportPage playerVitals vitalsEquipment localVitals hasReceivedVitals receivedVitalsRevision vitalsRevision vitalsBroadcastTimer' -split ' '
$parts['EtgMultiplayerStatsEquipment.cs'] = 'StatsEquipmentFlag StatsEquipmentOffset StatsEquipmentCapacity StatsEquipmentPagesPerSend statsEquipmentPages settlementEquipmentPages equipmentSettlement statsEquipment settlementEquipment StatsEquipmentTransfer SendStatsEquipment HandleStatsEquipment ApplyReceivedStatsEquipment ApplySettlementEquipment' -split ' '
$parts['EtgMultiplayerVitals.cs'] += 'vitalsSendEquipment vitalsSnapshotIncoming selfEquipScratch selfEquipIds selfEquipCachedText' -split ' '
$parts['EtgMultiplayerStatsEquipment.cs'] += 'statsSendEquipment nextStatsSendEquipment StatsWireEquipment WriteRunStatsNetworkRecord ReadRunStatsNetworkRecord' -split ' '
$parts['EtgMultiplayerCombat.cs'] += 'StatsMaxHistoryRecords WriteRunStatsRecord ReadRunStatsRecord WriteRunStatsShares WriteRunStatsCard StatsShareCompare RoomShareHash statsShareScratch WriteCardText ReadCardText StatsCardOffset StatsSharesOffset StatsParticipationOffset StatsIdentityOffset StatsFlagDeparted StatsFlagRetired MsgRunStats StatsRecordSize StatsSharesSize StatsMaxShares StatsShareSize StatsCardSize StatsCardItemsSize StatsMaxCardItems StatsCardItemsTextBytes StatsCardResourceBytes PlayerRunStats RoomLedgerShare' -split ' '
$parts['EtgMultiplayerMod.cs'] += 'MaxPeers'
$parts['EtgMultiplayerScoreboard.cs'] = @('ApplyCardItemsText')
$parts['EtgMultiplayerPersonalLootDedup.cs'] = @('RecordPersonalSlotEquipmentText')
$parts['EtgMultiplayerIdentity.cs'] = @('pickupWireMap')
$parts['EtgMultiplayerCombat.cs'] += 'MarkStatsBroadcastDirty'
$parts['EtgMultiplayerMenu.cs'] = @('MenuText')
$product = foreach ($file in $parts.Keys) {
    $plugin = Get-Plugin (Read-Syntax (Join-Path $src $file))
    $names = $parts[$file] -replace '^\?'
    foreach ($node in $plugin.Members) {
        if ($node.Identifier.ValueText -cin $names -or @($node.Declaration.Variables | Where-Object {$_.Identifier.ValueText -cin $names}).Count) { $node.ToString() }
    }
    if ($file -eq 'EtgMultiplayerVitals.cs') {
        # Exercise the complete real tick send block (including page cursor/clone/network vs host-local delivery).
        $tick = $plugin.Members | Where-Object {$_.Identifier.ValueText -ceq 'TickPlayerVitals'}
        $build = @($tick.DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and "$($_.Expression)" -ceq 'BuildVitalsReportPacket'})
        if ($build.Count -ne 1) { throw 'Missing production report send block.' }
        $block = $build[0].Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax] } | Select-Object -First 1
        'private void ReportTick() ' + $block.ToString()
    }
}
$generated = Join-Path $out Product.cs
[IO.File]::WriteAllText($generated, "using System; using System.Text; using System.Collections; using System.Collections.Generic; using System.Globalization; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($product -join "`n") + '} }')
# Keep native/transport boundaries from the established fixture. Add missing native fields via partial types;
# remove the two stand-ins whose implementations (profile authority and 0x8A) this suite actually executes.
$old = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-LegacyBoundary ActiveItemAuthorityTests.cs)).GetRoot()
$text = $old.ToFullString()
$removals = (Get-Plugin $old).Members | Where-Object {$_.Identifier.ValueText -cin 'IsManagedActiveProfile','SendCorpseBlastFx'}
foreach ($node in $removals | Sort-Object {$_.Span.Start} -Descending) { $text = $text.Remove($node.Span.Start, $node.Span.Length) }
$text = $text -creplace '\bclass (HealPlayerItem|RadialSlowItem|SpawnObjectPlayerItem|GameManager|PlayerController|HealthHaver|ExplosionData|CorpseExplodeActiveItem|Mathf|Exploder)\b','partial class $1'
$protocol = (Read-Syntax (Join-Path $src EtgMultiplayerProtocol.cs)).DescendantNodes() | Where-Object {$_.Identifier.ValueText -ceq 'WireProtocol'}
$wire = $protocol.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -cin 'Revision','Magic' }
$text = $text -replace '/\*REVISION\*/\d+', 'WireProtocol.Revision'
$boundary = Join-Path $out Boundary.cs
[IO.File]::WriteAllText($boundary,$text + "`nnamespace EtgMultiplayer { internal static class WireProtocol {" + (($wire | ForEach-Object {$_.ToString()}) -join "`n") + '} }')
$sources = @('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatCatalogHello.cs','EtgMultiplayerVitalsEquipmentWire.cs','EtgMultiplayerMeterWire.cs','EtgMultiplayerPersonalLootDedupRules.cs','EtgMultiplayerProjectileWire.cs') | ForEach-Object { Join-Path $src $_ }
$refs = Join-Path $src EtgMultiplayerCompatEquipmentRefs.cs
if (Test-Path -LiteralPath $refs) { $sources += $refs }
$exe = Join-Path $out Equipment.exe
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /utf8output /nowarn:0649,0169,0414 /define:ACTIVE_ITEM_AUTHORITY_BOUNDARY`;ACTIVE_ITEM_RETIREMENT_WINDOW /main:EtgMultiplayer.EtgMultiplayerPlugin "/out:$exe" $generated $boundary @sources (Join-Path $PSScriptRoot CompatConsumableTypes.cs) (Join-Path $PSScriptRoot CompatPlayerEquipmentTests.cs)
if ($LASTEXITCODE) { throw 'Fixture failed to compile; not a behavioral result.' }
& $exe; exit $LASTEXITCODE
