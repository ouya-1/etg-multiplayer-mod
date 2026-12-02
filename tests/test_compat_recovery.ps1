#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [string]$SourceRevision, [switch]$BaselineControl, [switch]$HotPaths, [switch]$EscrowOnly, [string]$OutputDirectory, [string]$MetronomeSource)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$fixture = Join-Path $PSScriptRoot 'CompatRecoveryTests.cs'
$src = (Resolve-Path -LiteralPath (Join-Path $SourceRoot src)).Path
$base = 'f74ec9da'
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
$members = [ordered]@{
    RecoveryState = 'RecoveryEquipment RecoveryInventory ValidateRecoveryInventory ValidateRecoveryAssets RequireRecovery WriteRecoveryEquipment ReadRecoveryEquipment EncodeRecoveryInventory DecodeRecoveryInventory MaxRecoveryBytes RecoveryMagic HostCheckpointFormat ClientJournalFormat RecoveryFormat PackRecoveryFile UnpackRecoveryFile ReadRecoveryFile'
    RecoveryJournal = 'ClientRecoveryJournal RecoveryDrop ValidateClientJournal ValidateClientRecoveryAssets EncodeClientJournal DecodeClientJournal'
    HostCheckpointState = 'HostCheckpoint CheckpointPlayer MaxCheckpointPlayerBytes CheckpointNativeContext ReadCheckpointBool ReadCheckpointBytes ReadCheckpointString WriteCheckpointString ReadCheckpointStats WriteCheckpointStats WriteCheckpointNativeContext ReadCheckpointNativeContext EncodeCheckpointPlayer DecodeCheckpointPlayer EncodeHostCheckpoint DecodeHostCheckpoint'
    NpcHostJournal = 'NpcHostJournal RecoveryKindNpcHost NpcHostJournalFormat ValidateNpcHostJournal EncodeNpcHostJournal DecodeNpcHostJournal'
    NpcContributions = 'NpcContribution NpcDebitEvidence MaxNpcContributions SameNpcEquipment ValidateNpcContributionInventory ValidateNpcContributionJournal WriteNpcContributions ReadNpcContributions'
    NpcRewardReceipt = 'NpcRewardEvidence ReadNpcRewardEvidence WriteNpcRewardEvidence ValidateNpcRewardGroups'
    NpcTradeStorage = 'ValidateNpcTradeEquipment EncodeNpcTradeEquipment DecodeNpcTradeEquipment'
    NpcCheckpoint = 'ValidateNpcCheckpoint ValidateNpcTradeCheckpoint HarmlessUnreservedNpcTrade'
    NpcGunslingTaskRecovery = 'NpcGunslingTask NpcGunslingPhase WriteNpcGunslingTasks ReadNpcGunslingTasks'
    GunSoulRecovery = 'GunSoulRecovery GunSoulBonfireRecovery GunSoulPileRecovery WriteGunSoulRecovery ReadGunSoulRecovery'
    NpcOxJournal = 'ReadNpcOxProgress WriteNpcOxProgress'
    NpcShopRecovery = 'NpcShopPersonal NpcShopRecovery NpcShopState NpcShopSlot WriteNpcShopPersonal ReadNpcShopPersonal WriteNpcShopRecovery ReadNpcShopRecovery ReadNpcShopState WriteNpcShopState'
    NpcWinchesterRecovery = 'NpcWinchesterGame NpcWinchesterPhase ReadNpcWinchesterGames WriteNpcWinchesterGames NpcWinchesterBitCount'
    NpcWinchesterShotsRecovery = 'NpcWinchesterShot ReadNpcWinchesterShots WriteNpcWinchesterShots'
    NpcWinchesterChestRecovery = 'NpcWinchesterChest NpcWinchesterChestItem WriteNpcWinchesterChest ReadNpcWinchesterChest'
    HostContinuation = 'InitializeHostCheckpoint SetHostCheckpointError'
    Reconnect = 'TryLoadBufferedClientJournal SetRecoveryError RecoverySlotPath'
    CrestRecovery = 'CrestRecoverySnapshot ValidateCrestRecovery WriteCrestRecovery ReadCrestRecovery'
    PickupState = 'PickupState EquipmentKind PickupStateMinimum MaxPickupStateBytes EncodePickupState DecodePickupState PickupStateEncodedSize EncodePickupStateCore DecodePickupStateCore'
    Pickups = 'MsgPickupDrop MsgPickupRemove MsgPickupSpawn PickupHeaderSize PickupSpawnLength ReadPickupMessage BuildPickupMessage IsCompletePickupStatePacket'
    Identity = 'pickupWireMap ReadParticipantId ProtocolRevision'
    NpcJailKey = 'NpcJailKeyId'
    World = 'WorldEnvelopeSize MsgWorldEnvelope'
    Vitals = 'PlayerVitals VitalsCoreSize VitalsEquipBytes VitalsRecordSize ReadVitalsRecord WriteVitalsRecord ReadVitalsCore WriteVitalsCore ReadRecoveryEquipmentText'
    Combat = 'PlayerRunStats RoomLedgerShare WriteRunStatsRecord ReadRunStatsRecord WriteRunStatsShares WriteRunStatsCard WriteCardText ReadCardText statsShareScratch StatsShareCompare RoomShareHash StatsFlagDeparted StatsFlagRetired StatsSharesOffset StatsCardOffset StatsRecordSize StatsIdentityOffset StatsParticipationOffset StatsShareSize StatsMaxShares StatsSharesSize StatsCardSize StatsCardItemsSize StatsMaxCardItems StatsCardItemsTextBytes StatsCardResourceBytes'
    Scoreboard = 'ApplyCardItemsText CardItemsText RecoveryInventoryItems AddRecoveryItem'
    Mod = 'Magic MaxPeers'
}
$whole = @('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatCatalogHello.cs','EtgMultiplayerCompatEquipmentRefs.cs','EtgMultiplayerCrestOfferingWire.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs','EtgMultiplayerNpcOxSourceWire.cs','EtgMultiplayerVitalsEquipmentWire.cs','EtgMultiplayerMeterWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerShrineMeta.cs','NpcTradeLedger.cs')
$run = New-OfflineFixture $OutputDirectory 'etgm-pr09-recovery-'
function Get-SourceText($file, $revision) {
    if (!$revision) { return [IO.File]::ReadAllText((Join-Path $src $file)) }
    $lines = git -C $SourceRoot show "${revision}:src/$file"
    if ($LASTEXITCODE) { throw "Missing $file at $revision" }
    return $lines -join "`n"
}
function Build-Runner($label, $revision, $current) {
    $select = [ordered]@{}; foreach($name in $members.Keys){$select[$name]=$members[$name]}
    $inputs=$whole
    if ($current) {
        $inputs+=@('EtgMultiplayerRecoveryPickupRefs.cs','EtgMultiplayerRecoveryPickupState.cs','EtgMultiplayerRecoveryRecordRefs.cs')
        $select.RecoveryState += ' RecoveryBodyFormat'; $select.NpcTradeStorage += ' WriteNpcTradeJournal ReadNpcTradeJournal'
        $select.HostContinuation+=' TryLoadBufferedHostCheckpoint'
    }
    if($MetronomeSource){ $select.RecoveryState+=' DeserializeRecoveryItem' }
    if($HotPaths -and $current){
        $select.HostContinuation+=' TickHostContinuation BeginCheckpointNativeRestore CheckpointNativeRestore CheckpointNativeRestoreMatches RequireCheckpointNativeRestore FailCheckpointNativeRestore ReleaseCheckpointRecoveryProtection ValidateHostCheckpointAssets CheckpointNativeRestoreCapacity checkpointNativeRestores activeCheckpointNativeRestore'
        $select.NpcCheckpoint+=' ValidateNpcCheckpointRestore'; $select.RecoveryCommit='RecoveryBytesSame'
    }
    $parts = foreach ($name in $select.Keys) {
        $file = "EtgMultiplayer$name.cs"
        $ast = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-SourceText $file $revision)).GetRoot()
        $plugin = $ast.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
        $names=$select[$name].Split(' ')
        if($name -ceq 'PickupState'){
            $names+=@('TryMetronomeGun','TryMetronomeLayout' | Where-Object {$_ -cin $plugin.Members.Identifier.ValueText})
        }
        foreach ($member in $names) {
            $nodes = @($plugin.Members | Where-Object { $_.Identifier.ValueText -ceq $member -or $member -cin $_.Declaration.Variables.Identifier.ValueText })
            if (!$nodes.Count) { throw "Missing product member $file $member" }
            foreach ($node in $nodes) { $node.ToString() }
        }
    }
    if (!$current) {
        # The stock input has no NPC data or modifiers. Extract the actual pre-tail outer writers
        # (not the current writer with its last call edited out), including its nested player writer.
        $oldNames='EncodeHostCheckpoint','EncodeCheckpointPlayer','EncodeClientJournal','EncodeRecoveryInventory'
        foreach($file in @('EtgMultiplayerRecoveryState.cs','EtgMultiplayerHostCheckpointState.cs','EtgMultiplayerRecoveryJournal.cs')){
            $ast=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-SourceText $file 'd8dde9b8')).GetRoot()
            foreach($node in $ast.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -cin $oldNames }) {
                $parts+=($node.ToString() -creplace '\bEncode(HostCheckpoint|CheckpointPlayer|ClientJournal|RecoveryInventory)\(', 'PreTail$1(')
            }
        }
    }
    $generated = Join-Path $run.Scratch "$label.cs"
    [IO.File]::WriteAllText($generated, 'using System; using System.Collections; using System.IO; using System.Net; using System.Text; using System.Collections.Generic; using System.Globalization; using System.Security.Cryptography; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($parts -join "`n") + '} }')
    $sources = foreach ($file in $inputs) {
        if ($revision) {
            $path = Join-Path $run.Scratch "$label-$file"
            [IO.File]::WriteAllText($path,(Get-SourceText $file $revision)); $path
        } else { Join-Path $src $file }
    }
    $exe = Join-Path $run.Scratch "$label.exe"
    $args = @('/nologo','/langversion:5','/codepage:65001','/nowarn:0649,0169,0414',"/out:$exe",$generated,$fixture) + $sources
    if($MetronomeSource){$args+=@('/define:PR09;METRONOME',(Join-Path $PSScriptRoot CompatMetronomeSubclassTests.cs),$nativeMetro)}
    elseif($HotPaths -and $current){$args+=@('/define:PR09;PR09_HOT',(Join-Path $PSScriptRoot CompatRecoveryHotTests.cs))}
    elseif($current){ $args+='/define:PR09' }
    $compile = Invoke-OfflineFixtureProcess $run "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" $args "compile-$label"
    if ($compile.ExitCode) { throw "Fixture did not compile (not a behavioral control):`n$($compile.Text)" }
    return $exe
}
try {
    if($MetronomeSource){
        # Compile the installed game's two actual methods into both endpoints; only the owner/inventory is a fixture.
        $ast=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Resolve-Path -LiteralPath $MetronomeSource))).GetRoot()
        $methods=@($ast.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'MetronomeItem' -and $_.Identifier.ValueText -cin @('MidGameSerialize','MidGameDeserialize') })
        if($methods.Count -ne 2){throw 'Metronome native source mismatch'}
        $nativeMetro=Join-Path $run.Scratch NativeMetronome.cs
        [IO.File]::WriteAllText($nativeMetro,'using System.Collections.Generic; public partial class MetronomeItem {'+($methods -join "`n")+'}')
        $pr09=Build-Runner 'pr09' '6f2401b6' $true
        $write=Invoke-OfflineFixtureProcess $run $pr09 @('write-metro') 'write-pr09-metro'
        if($write.ExitCode){throw "PR09 writer failed: $($write.Text)"}
        $runner=Build-Runner 'selected' $SourceRevision $true
        $test=Invoke-OfflineFixtureProcess $run $runner @('check-metro') 'check-metro'; $test.Text
        if($test.Text -notmatch '(?m)^METRO-SUBCLASS checks=\d+ failures=\d+'){throw 'Missing subclass result'}
        exit $test.ExitCode
    }
    if($EscrowOnly){
        $runner=Build-Runner 'escrow' $SourceRevision $true
        $test=Invoke-OfflineFixtureProcess $run $runner @('escrow') 'escrow'; $test.Text
        if($test.Text -notmatch '(?m)^PR09-ESCROW checks=\d+ failures=\d+'){throw 'Missing escrow summary'}
        exit $test.ExitCode
    }
    # The old bytes are produced by a separate executable compiled entirely from the PR08 tree;
    # neither a hand-written record nor a candidate with its marker stripped is a legacy writer.
    $writer = Build-Runner 'pr08' $base $false
    $write = Invoke-OfflineFixtureProcess $run $writer @('write-legacy') 'write-legacy'
    if ($write.ExitCode) { throw "Legacy writer failed:`n$($write.Text)" }
    if($HotPaths){
        # Only generate the selected legacy samples; do not rerun the 114-case regression.
        $runner = Build-Runner 'hot' $SourceRevision $true
        $test = Invoke-OfflineFixtureProcess $run $runner @('hot') 'hot'
        $test.Text
        if ($test.Text -notmatch '(?m)^PR09-HOT checks=\d+ failures=\d+') {throw 'Missing hot-path summary'}
        exit $test.ExitCode
    }
    $runner = if ($BaselineControl) { $writer } else { Build-Runner 'selected' $SourceRevision $true }
    $test = Invoke-OfflineFixtureProcess $run $runner @('exercise') 'exercise'
    $test.Text
    $programs = [ordered]@{pr08=$writer}; if(!$BaselineControl){$programs.selected=$runner}
    foreach($label in $programs.Keys){
        $gc = Invoke-OfflineFixtureProcess $run $programs[$label] @('allocate') "allocation-$label"
        if($gc.ExitCode){throw "Allocation measurement failed: $($gc.Text)"}; $gc.Text
    }
    if ($test.Text -notmatch '(?m)^PR09 checks=\d+ failures=\d+') { throw 'Missing behavioral summary' }
} finally { Remove-OfflineFixtureScratch $run }
exit $test.ExitCode
