#requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$srcDir = Join-Path $project 'src'
$worldLootPath = Join-Path $srcDir 'EtgMultiplayerWorldLoot.cs'
$statePath = Join-Path $srcDir 'EtgMultiplayerPickupState.cs'
$rulesPath = Join-Path $srcDir 'EtgMultiplayerPersonalLootDedupRules.cs'
$dedupPath = Join-Path $srcDir 'EtgMultiplayerPersonalLootDedup.cs'
$acqPath = Join-Path $srcDir 'EtgMultiplayerPickupAcquisition.cs'
$vitalsPath = Join-Path $srcDir 'EtgMultiplayerVitals.cs'
$pickupsPath = Join-Path $srcDir 'EtgMultiplayerPickups.cs'
$fixturePath = Join-Path $PSScriptRoot 'PersonalLootDedupTests.cs'

foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}

function Get-MemberText([string]$Text, [string]$Name, [string]$Label) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "SOURCE_SYNTAX_ERROR $Label" }
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $Name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Declaration.Variables.Identifier.ValueText -ccontains $Name)
    })
    if ($nodes.Count -ne 1) { throw "SOURCE_MEMBER_NOT_UNIQUE ${Label}:$Name" }
    return $nodes[0].ToFullString()
}

# Verify source wiring contracts
$worldLootText = [IO.File]::ReadAllText($worldLootPath)
$stateText = [IO.File]::ReadAllText($statePath)
$dedupText = [IO.File]::ReadAllText($dedupPath)
$acqText = [IO.File]::ReadAllText($acqPath)
$vitalsText = [IO.File]::ReadAllText($vitalsPath)
$pickupsText = [IO.File]::ReadAllText($pickupsPath)

if ($worldLootText -notmatch 'InstallPersonalLootDedupHooks\(harmony\)') { throw 'MISSING_HOOK_INSTALL' }
if ($worldLootText -match 'ClearWorldLootState\(\)[\s\S]*personalSlotSeenPickups\.Clear') { throw 'SEEN_CLEARED_ON_FLOOR_CHANGE' }
if ($acqText -notmatch 'MarkAcquiredEquipmentEncountered\(') { throw 'MISSING_ACQ_ENCOUNTER_SYNC' }
if ($vitalsText -notmatch 'RecordPersonalSlotEquipmentText\(') { throw 'MISSING_VITALS_SEEN_SYNC' }
if ($pickupsText -notmatch 'ResetPersonalLootRunHistory\(\)') { throw 'MISSING_RUN_RESET_CLEAR' }
if ($dedupText -notmatch 'typeof\(LootData\), "GetItemForPlayer"') { throw 'MISSING_LOOTDATA_PREFIX' }
if ($dedupText -notmatch 'typeof\(RewardManager\), "GetItemForPlayer"') { throw 'MISSING_REWARDMANAGER_PREFIX' }
if ($dedupText -notmatch 'SelectByWeightWithoutDuplicatesFullPrereqs') { throw 'MISSING_WEIGHTED_COLLECTION_PREFIX' }
if ($dedupText -notmatch 'SubshopStyleSelectByWeightWithoutDuplicatesFullPrereqs') { throw 'MISSING_WEIGHTED_SUBSHOP_PREFIX' }
if ($dedupText -notmatch 'typeof\(GunberMuncherController\), "GetItemForPlayer"') { throw 'MISSING_MUNCHER_PREFIX' }
if ($dedupText -notmatch 'typeof\(RewardPedestal\), "DetermineContents"') { throw 'MISSING_PEDESTAL_PREFIX' }
if ($dedupText -notmatch 'typeof\(GungeonEggItem\), "CreateRewardItem"') { throw 'MISSING_EGG_PREFIX' }
if ($dedupText -notmatch 'typeof\(WitchCauldronController\), "TossPlayerEquippedGun"') { throw 'MISSING_CAULDRON_PREFIX' }
if ($dedupText -notmatch 'typeof\(ShrineBenefit\), "ApplyBenefit"') { throw 'MISSING_SHRINE_PREFIX' }
if ($dedupText -notmatch 'typeof\(WallMimicController\), "BecomeMimic"') { throw 'MISSING_WALL_MIMIC_PREFIX' }
$continuationText = [IO.File]::ReadAllText((Join-Path $srcDir 'EtgMultiplayerHostContinuation.cs'))
if ($continuationText -notmatch 'RecordPersonalSlotEquipmentText\(pair\.Key') { throw 'MISSING_CONTINUATION_SEEN_SEED' }
Write-Output 'PASS source-wiring-contracts'

$tempOut = Join-Path ([IO.Path]::GetTempPath()) ('etgm-dedup-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempOut
try {
    $sb = [Text.StringBuilder]::new("using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    foreach ($name in @('personalRewardRolls', 'personalSlotSeenPickups', 'CollectPersonalSlotOwnedIds', 'RollPersonalRewardState', 'RollPersonalRewardIdForTest', 'RolledForAnySlot', 'RollRewardPickupId')) {
        $null = $sb.AppendLine((Get-MemberText $worldLootText $name 'worldloot'))
    }
    foreach ($name in @('PickupState', 'EquipmentKind')) {
        $null = $sb.AppendLine((Get-MemberText $stateText $name 'pickupstate'))
    }
    $null = $sb.AppendLine('} }')
    $projPath = Join-Path $tempOut 'projection.cs'
    $exePath = Join-Path $tempOut 'PersonalLootDedupTests.exe'
    [IO.File]::WriteAllText($projPath, $sb.ToString(), [Text.UTF8Encoding]::new($false))

    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exePath" /reference:System.dll /reference:System.Core.dll $projPath $rulesPath $fixturePath 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Output $_ }
        throw 'DEDUP_TEST_COMPILE_FAILED'
    }
    $run = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $run) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($run -contains 'SUMMARY PASS')) {
        throw 'DEDUP_TESTS_FAILED'
    }
} finally {
    if (Test-Path -LiteralPath $tempOut) { Remove-Item -LiteralPath $tempOut -Recurse -Force }
}
