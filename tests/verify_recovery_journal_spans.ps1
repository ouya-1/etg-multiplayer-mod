param(
    [Parameter(Mandatory)][string]$Run,
    [Parameter(Mandatory)][string]$Out,
    [string]$Manifest = '',
    [switch]$IncludeCommitLease,
    [switch]$HostContinuation
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$Run = (Resolve-Path -LiteralPath $Run).Path
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$inputs = Join-Path $Run 'inputs'
$generatedPath = Join-Path $inputs 'JournalProductMembers.cs'
if (-not $Manifest) { $Manifest = "$generatedPath.identity.json" }
$Manifest = (Resolve-Path -LiteralPath $Manifest).Path
$project = Split-Path -Parent $PSScriptRoot
function Identity([string]$Path) {
    [ordered]@{path=$Path;sha256=(Get-FileHash -LiteralPath $Path).Hash}
}
$parser = @(foreach ($name in @('Microsoft.CodeAnalysis.CSharp', 'Microsoft.CodeAnalysis')) {
    $path = Join-Path $project "tools/sync_audit/bin/Debug/net8.0/$name.dll"
    Add-Type -Path $path
    Identity $path
})
$members = @{
    'EtgMultiplayerMod.cs' = @('BeginRecoveryBarrier','RecoveryBaselineReady','TickRecoveryBarrier','RecoveryNamespaceMatches')
    'EtgMultiplayerCurrency.cs' = @('IncomeDomainProvider','IncomeDomainReady','OnIncomeRecoveryCancelled',
        'IncomeApplicationReady','InstallIncomeBaseline','InstallBaselineCoinState','baselineIdFrom','SyntheticCommit',
        'CommitContentHash','RequestIncomePersist','TickIncomePersist','WriteIncomeJournal','IncomePersistRetrySeconds',
        'IncomePersistMaxAttempts','RecoveryKindIncome','TryPrepareBaselineCoinState','CoinBaselineCoinSize',
        'AckNeedBaseline','pendingCoinExpirations','ReconcileIncomeJournal')
    'EtgMultiplayerCoinBaselineTransfer.cs' = @('coinSnapshotApplying','coinSnapshotRevisionBoundary')
    'EtgMultiplayerReconnect.cs' = @('PersistClientRecovery','PrepareRecoveryForFloorLoad','TickClientRecovery',
        'ClientInventoryPreparation','clientInventoryPreparation','ClearClientInventoryPreparation',
        'ClientInventoryPreparationMatches','RequireClientInventoryPreparation')
    'EtgMultiplayerHostContinuation.cs' = @('RestoreCheckpointPlayer','TickHostContinuation')
    'EtgMultiplayerNpcHostJournal.cs' = @('RecoveryKindNpcHost','NpcHostJournalFormat')
    'EtgMultiplayerRecoveryJournal.cs' = @('RecoveryDrop','ClientRecoveryJournal','ValidateClientJournal',
        'EncodeClientJournal','DecodeClientJournal','CaptureClientJournal','RestoreClientJournal','ValidateClientRecoveryAssets')
    'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes','RecoverySelectedItem','applyingRecovery',
        'RecoveryEquipment','RecoveryInventory','CaptureRecoveryEquipment','CaptureRecoveryInventory',
        'RequireRecovery','ValidateRecoveryInventory','WriteRecoveryEquipment','ReadRecoveryEquipment',
        'EncodeRecoveryInventory','DecodeRecoveryInventory','ValidateRecoveryAssets','ApplyRecoveryInventory',
        'RecoveryMagic','RecoveryFormat','ClientJournalFormat','PackRecoveryFile','UnpackRecoveryFile',
        'CreateRecoveryItem','RecoveryItemMounted','MountRecoveryItem','MountRecoveryGun','DeserializeRecoveryItem',
        'RestoreFallbackGun','recoveryInventoryQuarantine')
}
$hostTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerHostContinuation.cs')))
$hostMethods = @($hostTree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
} | ForEach-Object { $_.Identifier.ValueText })
if ($hostMethods -ccontains 'BeginCheckpointNativeRestore') {
    $members['EtgMultiplayerHostContinuation.cs'] += @('CheckpointNativeRestoreCapacity','checkpointNativeRestores',
        'activeCheckpointNativeRestore','CheckpointNativeRestore','BeginCheckpointNativeRestore',
        'CheckpointNativeRestoreMatches','RequireCheckpointNativeRestore','FailCheckpointNativeRestore')
    if ($hostMethods -ccontains 'ReleaseCheckpointRecoveryProtection') {
        $members['EtgMultiplayerHostContinuation.cs'] += 'ReleaseCheckpointRecoveryProtection'
    }
}
if ($HostContinuation) {
    $members['EtgMultiplayerHostContinuation.cs'] += 'PrepareHostContinuationForFloorLoad'
}
$expected = [Collections.Generic.List[object]]::new()
$declarations = [Collections.Generic.List[string]]::new()
function Read-Members([string]$file, [string[]]$selections, [bool]$projected) {
    $path = Join-Path $inputs $file
    $text = [IO.File]::ReadAllText($path)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $root = $tree.GetRoot()
    $identity = Identity $path
    foreach ($name in $selections) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($nodes.Count -ne 1) { throw "Source member contract is not unique: $file $name" }
        $node = $nodes[0]
        if ($projected) { $declarations.Add($text.Substring($node.FullSpan.Start, $node.FullSpan.Length)) }
        $expected.Add([ordered]@{
            source=$path;sha256=$identity.sha256;member=$name
            start=$node.FullSpan.Start;length=$node.FullSpan.Length
            firstLine=$tree.GetLineSpan($node.Span).StartLinePosition.Line + 1
        })
    }
}
foreach ($file in ($members.Keys | Sort-Object)) { Read-Members $file $members[$file] $true }
$prefix = (@('System.IO','System.Net','System.Reflection','System.Security.Cryptography',
    'System','System.Collections.Generic','System.Text','UnityEngine') | ForEach-Object { "using $_;`n" }) -join ''
$prefix += "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"
$generated = $prefix + ($declarations -join "`n") + "`n} }`n"
$data = Get-Content -LiteralPath $Manifest -Raw | ConvertFrom-Json
if (-not [string]::Equals([IO.File]::ReadAllText($generatedPath), $generated, [StringComparison]::Ordinal)) {
    throw 'Generated code differs from complete recovery source projection.'
}
if ($data.members.Count -ne $expected.Count) { throw 'Source span manifest member count differs.' }
for ($i = 0; $i -lt $expected.Count; $i++) {
    foreach ($property in @('source','sha256','member','start','length','firstLine')) {
        if ($data.members[$i].$property -cne $expected[$i][$property]) {
            throw "Source span manifest differs: $i $property"
        }
    }
}
$generatedIdentity = Identity $generatedPath
if ($data.output.path -cne $generatedIdentity.path -or $data.output.sha256 -cne $generatedIdentity.sha256) {
    throw 'Generated source identity differs.'
}
$extractor = Identity (Join-Path $project 'tools/extract_product_members.ps1')
if ($data.extractor.path -cne $extractor.path -or $data.extractor.sha256 -cne $extractor.sha256 -or
    (Get-FileHash -LiteralPath (Join-Path $inputs 'extract_product_members.ps1')).Hash -cne $extractor.sha256) {
    throw 'Source extractor identity differs.'
}
if ($data.parser.Count -ne $parser.Count) { throw 'Source parser input count differs.' }
for ($i = 0; $i -lt $parser.Count; $i++) {
    if ($data.parser[$i].path -cne $parser[$i].path -or $data.parser[$i].sha256 -cne $parser[$i].sha256) {
        throw "Source parser identity differs: $i"
    }
}
$projectionCount = $expected.Count
if ($IncludeCommitLease) {
    Read-Members 'EtgMultiplayerRecoveryCommit.cs' @(
        'CaptureClientJournalRestore', 'ClientJournalRestoreCurrent') $false
}
[ordered]@{
    status='PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE';contractVersion=1
    projectionMemberCount=$projectionCount;commitLeaseIncluded=[bool]$IncludeCommitLease
    hostContinuationIncluded=[bool]$HostContinuation
    memberCount=$expected.Count;verifier=(Identity $PSCommandPath);parser=$parser;extractor=$extractor
    manifest=(Identity $Manifest);generated=$generatedIdentity;members=@($expected);productMethods=$members
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $Out -Encoding utf8NoBOM
Write-Output "RECOVERY_JOURNAL_SOURCE_PROJECTION members=$($expected.Count) out=$Out"
